using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>ikas's wire shapes into the DTOs the screens read.</summary>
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
            Blank(order.Customer?.Phone) ?? Blank(order.BillingAddress?.Phone),
            Blank(order.Customer?.Email)
        );

    public static IkasOrderDetailDto ToDetail(WireOrder order) =>
        new(
            order.Id,
            order.OrderNumber ?? order.Id,
            Instant(order.OrderedAt) ?? DateTimeOffset.UnixEpoch,
            Instant(order.PaidAt),
            Instant(order.CancelledAt),
            order.Status ?? "UNKNOWN",
            order.OrderPaymentStatus,
            order.OrderPackageStatus,
            order.TotalPrice ?? 0,
            order.TotalFinalPrice ?? 0,
            order.CurrencyCode ?? "TRY",
            order.SalesChannel?.Name,
            Blank(order.Note),
            order.Customer is { } c ? new IkasCustomerDto(Blank(c.FullName), Blank(c.Email), Blank(c.Phone)) : null,
            Address(order.BillingAddress),
            Address(order.ShippingAddress),
            [
                .. (order.OrderLineItems ?? []).Select(line => new IkasOrderLineDto(
                    line.Id ?? string.Empty,
                    line.Variant?.Name ?? string.Empty,
                    Blank(line.Variant?.Sku),
                    line.Quantity ?? 0,
                    line.Price ?? 0,
                    line.DiscountPrice,
                    line.FinalPrice ?? line.DiscountPrice ?? line.Price ?? 0,
                    line.TaxValue,
                    line.Status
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
            [.. (order.PaymentMethods ?? []).Select(p => new IkasPaymentDto(p.Type ?? "OTHER", Blank(p.PaymentGatewayName), p.Price))],
            [.. (order.Invoices ?? []).Select(Invoice)]
        );

    public static IkasInvoiceDto Invoice(WireInvoice invoice) =>
        new(
            invoice.Id,
            invoice.InvoiceNumber ?? invoice.Id,
            invoice.Type ?? "OTHER",
            Instant(invoice.CreatedAt),
            invoice.HasPdf ?? false,
            Blank(invoice.AppName)
        );

    /// <summary>ikas timestamps are JavaScript dates: milliseconds since the Unix epoch.</summary>
    internal static DateTimeOffset? Instant(double? epochMilliseconds) =>
        epochMilliseconds is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(ms)) : null;

    /// <summary>The company when the order is billed to one, else the person on the bill, else the account.</summary>
    private static string? CustomerName(WireOrder order)
    {
        var billing = order.BillingAddress;
        if (Blank(billing?.Company) is { } company)
            return company;

        var person = Blank($"{billing?.FirstName} {billing?.LastName}".Trim());
        return person ?? Blank(order.Customer?.FullName);
    }

    private static bool IsCorporate(WireAddress? billing) => Blank(billing?.TaxNumber) is not null;

    private static IkasAddressDto? Address(WireAddress? address) =>
        address is null
            ? null
            : new IkasAddressDto(
                Blank(address.FirstName),
                Blank(address.LastName),
                Blank(address.Company),
                Blank(address.TaxNumber),
                Blank(address.TaxOffice),
                Blank(address.IdentityNumber),
                Blank(address.Phone),
                Blank(address.AddressLine1),
                Blank(address.AddressLine2),
                Blank(address.PostalCode),
                Blank(address.District?.Name),
                Blank(address.City?.Name),
                Blank(address.State?.Name),
                Blank(address.Country?.Name)
            );

    /// <summary>Checkout forms send empty strings for skipped fields; the screens want "absent".</summary>
    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
