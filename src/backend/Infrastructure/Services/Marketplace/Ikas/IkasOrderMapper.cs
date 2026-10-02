using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>ikas's wire shapes into the DTOs the screens read.</summary>
/// <remarks>
/// Text goes through <see cref="StringExtensions.TrimToNull"/>: checkout forms send empty strings for skipped fields, and
/// the screens want "absent".
/// </remarks>
internal static class IkasOrderMapper
{
    public static IkasOrderListItemDto ToListItem(WireOrder order) =>
        new(
            order.Id,
            order.OrderNumber ?? order.Id,
            Instant(order.OrderedAt) ?? DateTimeOffset.UnixEpoch,
            order.Status ?? "UNKNOWN",
            order.OrderPaymentStatus,
            order.OrderPackageStatus,
            order.TotalFinalPrice ?? 0,
            order.CurrencyCode ?? "TRY",
            CustomerName(order),
            IsCorporate(order.BillingAddress),
            order.Invoices?.Count ?? 0,
            order.Customer?.Phone.TrimToNull() ?? order.BillingAddress?.Phone.TrimToNull(),
            order.Customer?.Email.TrimToNull()
        );

    public static IkasOrderChange ToChange(WireOrder order) =>
        new(
            order.Id,
            Instant(order.OrderedAt) ?? DateTimeOffset.UnixEpoch,
            order.Status ?? "UNKNOWN",
            order.OrderPaymentStatus,
            order.OrderPackageStatus,
            order.Invoices?.Count ?? 0
        );

    public static IkasOrderDetailDto ToDetail(WireOrder order) =>
        new(
            order.Id,
            order.OrderNumber ?? order.Id,
            Instant(order.OrderedAt) ?? DateTimeOffset.UnixEpoch,
            Instant(order.CancelledAt),
            order.Status ?? "UNKNOWN",
            order.OrderPaymentStatus,
            order.OrderPackageStatus,
            order.TotalPrice ?? 0,
            order.TotalFinalPrice ?? 0,
            order.CurrencyCode ?? "TRY",
            order.SalesChannel?.Name,
            order.Note.TrimToNull(),
            order.Customer is { } c ? new IkasCustomerDto(c.FullName.TrimToNull(), c.Email.TrimToNull(), c.Phone.TrimToNull()) : null,
            Address(order.BillingAddress),
            Address(order.ShippingAddress),
            [
                .. (order.OrderLineItems ?? []).Select(line => new IkasOrderLineDto(
                    line.Id ?? string.Empty,
                    line.Variant?.Name ?? string.Empty,
                    line.Variant?.Sku.TrimToNull(),
                    line.Quantity ?? 0,
                    line.Price ?? 0,
                    line.DiscountPrice
                )),
            ],
            [.. (order.ShippingLines ?? []).Select(s => new IkasChargeDto(s.Title ?? string.Empty, s.FinalPrice ?? 0, IsDiscount: false))],
            [
                .. (order.OrderAdjustments ?? []).Select(a => new IkasChargeDto(
                    a.Name ?? string.Empty,
                    a.Amount ?? 0,
                    IsDiscount: string.Equals(a.Type, "DECREMENT", StringComparison.OrdinalIgnoreCase)
                )),
            ],
            [.. (order.TaxLines ?? []).Select(t => new IkasTaxLineDto(t.Rate ?? 0, t.Price ?? 0))],
            [.. (order.PaymentMethods ?? []).Select(p => new IkasPaymentDto(p.Type ?? "OTHER", p.PaymentGatewayName.TrimToNull(), p.Price))],
            [.. (order.Invoices ?? []).Select(Invoice)]
        );

    /// <summary>An order as it is invoiced: the detail's parties and money, with lines carrying what each sold for.</summary>
    public static IkasInvoiceSource ToInvoiceSource(WireOrder order)
    {
        var detail = ToDetail(order);
        return new IkasInvoiceSource(
            detail.Id,
            detail.OrderNumber,
            detail.OrderedAt,
            detail.CancelledAt,
            detail.Status,
            detail.PaymentStatus,
            detail.PackageStatus,
            detail.TotalFinalPrice,
            detail.CurrencyCode,
            detail.Customer,
            detail.BillingAddress,
            detail.ShippingAddress,
            InvoiceLines(order),
            detail.Payments,
            detail.Invoices.Count
        );
    }

    /// <summary>
    /// The lines with what each sold for, after its share of the order's discounts: ikas's <c>finalPrice</c>, else its
    /// sale price.
    /// </summary>
    /// <remarks>
    /// ikas documents <c>finalPrice</c> as "the final price of the order line item" without saying whether that is a piece
    /// or the whole line; on the stores read it summed to the order's total, with one piece a line. So each order is read
    /// both ways — as given, and times the quantity — and the reading that comes closer to the order's total is taken.
    /// Only the lines' proportions matter after that: the invoice shares the order's total over them.
    /// </remarks>
    private static IReadOnlyList<IkasInvoiceSourceLine> InvoiceLines(WireOrder order)
    {
        var lines = order.OrderLineItems ?? [];
        var total = order.TotalFinalPrice ?? 0;

        static decimal Price(WireLine line) => line.FinalPrice ?? line.DiscountPrice ?? line.Price ?? 0;
        static decimal Quantity(WireLine line) => line.Quantity is > 0 ? line.Quantity.Value : 1;

        var asLine = lines.Sum(Price);
        var perPiece = lines.Sum(l => Price(l) * Quantity(l));
        var timesQuantity = Math.Abs(perPiece - total) < Math.Abs(asLine - total);

        return
        [
            .. lines.Select(line => new IkasInvoiceSourceLine(
                line.Variant?.Name.TrimToNull() ?? "-",
                Quantity(line),
                timesQuantity ? Price(line) * Quantity(line) : Price(line)
            )),
        ];
    }

    public static IkasInvoiceDto Invoice(WireInvoice invoice) =>
        new(
            invoice.Id,
            invoice.InvoiceNumber ?? invoice.Id,
            invoice.Type ?? "OTHER",
            Instant(invoice.CreatedAt),
            invoice.HasPdf ?? false,
            invoice.AppName.TrimToNull()
        );

    /// <summary>ikas timestamps are JavaScript dates: milliseconds since the Unix epoch.</summary>
    internal static DateTimeOffset? Instant(double? epochMilliseconds) =>
        epochMilliseconds is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(ms)) : null;

    /// <summary>The company when the order is billed to one, else the person on the bill, else the account.</summary>
    private static string? CustomerName(WireOrder order)
    {
        var billing = order.BillingAddress;
        if (billing?.Company.TrimToNull() is { } company)
            return company;

        var person = $"{billing?.FirstName} {billing?.LastName}".TrimToNull();
        return person ?? order.Customer?.FullName.TrimToNull();
    }

    private static bool IsCorporate(WireAddress? billing) => billing?.TaxNumber.TrimToNull() is not null;

    private static IkasAddressDto? Address(WireAddress? address) =>
        address is null
            ? null
            : new IkasAddressDto(
                address.FirstName.TrimToNull(),
                address.LastName.TrimToNull(),
                address.Company.TrimToNull(),
                address.TaxNumber.TrimToNull(),
                address.TaxOffice.TrimToNull(),
                address.IdentityNumber.TrimToNull(),
                address.Phone.TrimToNull(),
                address.AddressLine1.TrimToNull(),
                address.AddressLine2.TrimToNull(),
                address.PostalCode.TrimToNull(),
                address.District?.Name.TrimToNull(),
                address.City?.Name.TrimToNull(),
                address.State?.Name.TrimToNull(),
                address.Country?.Name.TrimToNull()
            );
}
