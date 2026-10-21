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
            order.PaymentMethods?.Select(p => p.Type.TrimToNull()).FirstOrDefault(type => type is not null),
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
            Instant(order.CancelledAt),
            LineStates(order),
            order.Invoices?.Count ?? 0
        );

    public static IkasOrderClosureSnapshot ToClosureSnapshot(WireOrder order) =>
        new(order.Id, order.Status ?? "UNKNOWN", order.OrderPackageStatus, Instant(order.CancelledAt), LineStates(order));

    private static IReadOnlyList<IkasLineState> LineStates(WireOrder order) =>
        [.. (order.OrderLineItems ?? []).Select(line => new IkasLineState(line.Status ?? "UNKNOWN", Quantity(line)))];

    /// <summary>
    /// How many of the line's product the order holds — one, when ikas leaves it out: a line exists for at least one. One
    /// reading for every use, so the closure rules count a line the same from any read of the order.
    /// </summary>
    private static decimal Quantity(WireLine line) => line.Quantity is > 0 ? line.Quantity.Value : 1;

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

    /// <summary>An order as it is invoiced: the detail's parties and money, and the products the invoice names.</summary>
    public static IkasInvoiceSource ToInvoiceSource(WireOrder order)
    {
        var detail = ToDetail(order);
        return new IkasInvoiceSource(
            detail.Id,
            detail.OrderNumber,
            detail.OrderedAt,
            Instant(order.PaidAt),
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
    /// The products as the invoice's note names them, and the state each is in — no money: the invoice is figured on the
    /// order's total alone (<c>SpecialBasePlan</c>), never line by line.
    /// </summary>
    private static IReadOnlyList<IkasInvoiceSourceLine> InvoiceLines(WireOrder order) =>
        [
            .. (order.OrderLineItems ?? []).Select(line => new IkasInvoiceSourceLine(
                line.Variant?.Name.TrimToNull() ?? "-",
                Quantity(line),
                line.Status ?? "UNKNOWN"
            )),
        ];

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
