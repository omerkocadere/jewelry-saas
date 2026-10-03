using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>
/// The invoice an ikas order would get under the shop's settings — or why it gets none. Figured, not issued: the preview
/// shows it, and the issuer claims it.
/// </summary>
/// <param name="Buyer">The buyer as the order names them. A test invoice replaces a person with a stand-in later.</param>
/// <param name="IsPaid">ikas reports the payment taken.</param>
public sealed record OrderInvoiceDraft(SpecialBasePlan Plan, InvoiceBuyer Buyer, bool IsPaid)
{
    public static Result<OrderInvoiceDraft> Prepare(InvoicingSettings settings, IkasInvoiceSource order)
    {
        if (settings.CanIssue(InvoiceSourceKind.ChannelOrder) is { IsFailure: true } notReady)
            return Result.Failure<OrderInvoiceDraft>(notReady.Error);

        if (IsClosed(order))
            return Result.Failure<OrderInvoiceDraft>(InvoicingErrors.OrderCancelled);

        // An invoice recorded in ikas that we did not write is one cut elsewhere: ours would be the second.
        if (order.InvoiceCount > 0)
            return Result.Failure<OrderInvoiceDraft>(InvoicingErrors.InvoicedInIkas);

        var plan = SpecialBasePlan.Create(
            TaxScheme.GoldSpecialBase,
            order.TotalFinalPrice,
            order.CurrencyCode,
            settings.LaborSharePercent!.Value,
            TaxSchemes.DefaultVatPercent,
            [.. order.Lines.Select(l => new InvoicedItem { Name = l.Name, Quantity = l.Quantity > 0m ? l.Quantity : 1m })]
        );
        if (plan.IsFailure)
            return Result.Failure<OrderInvoiceDraft>(plan.Error);

        return new OrderInvoiceDraft(plan.Value, BuyerOf(order), string.Equals(order.PaymentStatus, IkasPaymentStatuses.Paid, StringComparison.Ordinal));
    }

    /// <summary>Cancelled, refunded, or asked to be — never invoiced, by the button or by the run.</summary>
    public static bool IsClosed(IkasInvoiceSource order) =>
        order.CancelledAt is not null || IsClosed(order.Status, order.PackageStatus, order.PaymentStatus);

    /// <summary>The same, from what a list row carries.</summary>
    public static bool IsClosed(string status, string? packageStatus, string? paymentStatus) =>
        IkasPackageStatuses.Closed.Contains(status)
        || (packageStatus is { } parcel && IkasPackageStatuses.Closed.Contains(parcel))
        || string.Equals(paymentStatus, IkasPaymentStatuses.Refunded, StringComparison.Ordinal);

    /// <summary>
    /// The buyer from the billing address — the shipping one, and the account, filling what it leaves out. A tax number
    /// bills a business: a company by its VKN, or a sole trader by the TCKN they are taxed under, who is a person on the
    /// invoice too. A person without a valid TCKN is GİB's unidentified person.
    /// </summary>
    public static InvoiceBuyer BuyerOf(IkasInvoiceSource order)
    {
        var address = order.BillingAddress ?? order.ShippingAddress;
        var person = PersonName(address, order.Customer);
        var line = string.Join(' ', new[] { address?.AddressLine1, address?.AddressLine2 }.Select(l => l.TrimToNull()).OfType<string>());
        var taxNumber = address?.TaxNumber.DigitsOnly() is { Length: 10 or 11 } number ? number : null;
        var identity =
            taxNumber
            ?? (address?.IdentityNumber.DigitsOnly() is { Length: 11 } tckn ? tckn : InvoiceBuyer.UnidentifiedPerson);

        return new InvoiceBuyer(
            identity,
            taxNumber is null ? null : address?.Company.TrimToNull() ?? person.Joined,
            person.First,
            person.Family,
            taxNumber is null ? null : address?.TaxOffice,
            line.TrimToNull() ?? "-",
            address?.District ?? address?.State ?? address?.City ?? "-",
            address?.City ?? address?.State ?? "-",
            address?.Country ?? "Türkiye",
            order.Customer?.Email,
            address?.Phone ?? order.Customer?.Phone
        );
    }

    /// <summary>The person on the bill, else the account's name split at its last space.</summary>
    private static (string First, string Family, string Joined) PersonName(IkasAddressDto? address, IkasCustomerDto? customer)
    {
        if (address?.FirstName is { } first && address.LastName is { } last)
            return (first, last, $"{first} {last}");

        var full = customer?.FullName ?? $"{address?.FirstName} {address?.LastName}".TrimToNull() ?? "-";
        var (firstName, familyName) = InvoiceParty.SplitName(full);
        return (firstName, familyName, full);
    }
}
