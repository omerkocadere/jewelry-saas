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
    /// <summary>
    /// States an order is not invoiced in — cancelled or refunded, or on the way to being. ikas does not keep them
    /// consistent (a cash-on-delivery order cancelled before delivery keeps payment WAITING and no <c>cancelledAt</c>),
    /// so the order's own status and its parcel's are both read.
    /// </summary>
    private static readonly IReadOnlySet<string> Closed = new HashSet<string>(StringComparer.Ordinal)
    {
        "CANCELLED",
        "PARTIALLY_CANCELLED",
        "CANCEL_REQUESTED",
        "REFUNDED",
        "PARTIALLY_REFUNDED",
        "REFUND_REQUESTED",
        "REFUND_REQUEST_ACCEPTED",
    };

    public static Result<OrderInvoiceDraft> Prepare(InvoicingSettings settings, IkasInvoiceSource order)
    {
        if (settings.CanIssue() is { IsFailure: true } notReady)
            return Result.Failure<OrderInvoiceDraft>(notReady.Error);

        if (IsClosed(order))
            return Result.Failure<OrderInvoiceDraft>(InvoicingErrors.OrderCancelled);

        // An invoice recorded in ikas that we did not write is one cut elsewhere: ours would be the second.
        if (order.InvoiceCount > 0)
            return Result.Failure<OrderInvoiceDraft>(InvoicingErrors.InvoicedInIkas);

        var plan = SpecialBasePlan.Create(
            order.TotalFinalPrice,
            order.CurrencyCode,
            settings.LaborSharePercent!.Value,
            [.. order.Lines.Select(l => new InvoicedItem { Name = l.Name, Quantity = l.Quantity > 0m ? l.Quantity : 1m })]
        );
        if (plan.IsFailure)
            return Result.Failure<OrderInvoiceDraft>(plan.Error);

        return new OrderInvoiceDraft(plan.Value, BuyerOf(order), string.Equals(order.PaymentStatus, "PAID", StringComparison.Ordinal));
    }

    /// <summary>Cancelled, refunded, or asked to be — never invoiced, by the button or by the run.</summary>
    public static bool IsClosed(IkasInvoiceSource order) =>
        order.CancelledAt is not null || IsClosed(order.Status, order.PackageStatus, order.PaymentStatus);

    /// <summary>The same, from what a list row carries.</summary>
    public static bool IsClosed(string status, string? packageStatus, string? paymentStatus) =>
        Closed.Contains(status)
        || (packageStatus is { } parcel && Closed.Contains(parcel))
        || string.Equals(paymentStatus, "REFUNDED", StringComparison.Ordinal);

    /// <summary>
    /// The buyer from the billing address — the shipping one, and the account, filling what it leaves out. A tax number
    /// makes a company; a person without a valid TCKN is GİB's unidentified person.
    /// </summary>
    public static InvoiceBuyer BuyerOf(IkasInvoiceSource order)
    {
        var address = order.BillingAddress ?? order.ShippingAddress;
        var taxNumber = Digits(address?.TaxNumber) is { Length: 10 or 11 } vkn ? vkn : null;
        var place = new
        {
            Line = string.Join(' ', new[] { address?.AddressLine1, address?.AddressLine2 }.Select(l => l.TrimToNull()).OfType<string>()),
            District = address?.District ?? address?.State ?? address?.City ?? "-",
            City = address?.City ?? address?.State ?? "-",
            Country = address?.Country ?? "Türkiye",
        };
        var email = order.Customer?.Email;
        var phone = address?.Phone ?? order.Customer?.Phone;

        if (taxNumber is not null)
        {
            var title = address?.Company ?? PersonName(address, order.Customer).Joined;
            return new InvoiceBuyer(
                taxNumber,
                IsCompany: true,
                title,
                FamilyName: null,
                address?.TaxOffice,
                place.Line.TrimToNull() ?? "-",
                place.District,
                place.City,
                place.Country,
                email,
                phone
            );
        }

        var person = PersonName(address, order.Customer);
        var identity = Digits(address?.IdentityNumber) is { Length: 11 } tckn ? tckn : InvoiceBuyer.UnidentifiedPerson;
        return new InvoiceBuyer(
            identity,
            IsCompany: false,
            person.First,
            person.Family,
            TaxOffice: null,
            place.Line.TrimToNull() ?? "-",
            place.District,
            place.City,
            place.Country,
            email,
            phone
        );
    }

    /// <summary>The person on the bill, else the account's name split at its last space.</summary>
    private static (string First, string Family, string Joined) PersonName(IkasAddressDto? address, IkasCustomerDto? customer)
    {
        if (address?.FirstName is { } first && address.LastName is { } last)
            return (first, last, $"{first} {last}");

        var full = customer?.FullName ?? $"{address?.FirstName} {address?.LastName}".TrimToNull() ?? "-";
        var split = full.LastIndexOf(' ');
        return split > 0 ? (full[..split], full[(split + 1)..], full) : (full, "-", full);
    }

    private static string? Digits(string? value) =>
        value is null ? null : new string([.. value.Where(char.IsAsciiDigit)]).TrimToNull();
}
