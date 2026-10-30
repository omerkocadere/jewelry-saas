using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Closures;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>
/// The invoice an ikas order would get under the tenant's settings — or why it gets none. Figured, not issued: the preview
/// shows it, and the issuer claims it.
/// </summary>
/// <param name="Plan">Gold exempt under 230 at the tenant's own share, or the one the owner typed, both lines named for the tenant's word for what it sold: an order carries nothing a share could be read from. At a share of 0, a plain sale (<see cref="PlanOf"/>).</param>
/// <param name="Buyer">The buyer as the order names them. A test invoice replaces a person with a stand-in later.</param>
/// <param name="IsPaid">ikas reports the payment taken.</param>
/// <param name="OrderedAt">When the order was placed.</param>
/// <param name="Payment">How it was paid — an internet sale's e-Arşiv invoice says.</param>
public sealed record OrderInvoiceDraft(
    InvoicePlan Plan,
    InvoiceBuyer Buyer,
    bool IsPaid,
    DateTimeOffset OrderedAt,
    OnlinePayment Payment
)
{
    /// <summary>The draft as the issuer takes it.</summary>
    public InvoiceDraft Invoice => new(Plan, Buyer, OrderedAt, Payment);

    /// <param name="laborSharePercent">
    /// The share to invoice it at — the owner's, typed for this order; at 0 the order is a plain sale, taxed on all of it.
    /// Left empty, the tenant's own.
    /// </param>
    public static Result<OrderInvoiceDraft> Prepare(
        InvoicingSettings settings,
        IkasInvoiceSource order,
        decimal? laborSharePercent = null
    )
    {
        if (settings.CanIssue(InvoiceSourceKind.ChannelOrder) is { IsFailure: true } notReady)
            return Result.Failure<OrderInvoiceDraft>(notReady.Error);

        // Cancelled, refunded, or asked to be — never invoiced from here, by the button or by the run. Nor is an order
        // closed in part, down to a single line: ikas leaves a line cancel CREATED and the order's total as it was, so its
        // invoice would carry what the buyer no longer has. What closed is read by the closure check's own rule, so the
        // refusal and the warning never disagree on whole or part. Refused either way; which refusal decides what becomes
        // of the order. The part of an order that stands still needs its invoice — from elsewhere — so the owner has to
        // hear of it, while an order gone whole needs none.
        var closure = OrderClosureRules.Of(order);
        if (closure is not null || IsClosed(order.Status, order.PackageStatus, order.PaymentStatus))
            return Result.Failure<OrderInvoiceDraft>(
                closure is { } some && !some.IsFull()
                    ? InvoicingErrors.OrderPartlyClosed
                    : InvoicingErrors.OrderCancelled
            );

        // An invoice recorded in ikas that we did not write is one cut elsewhere: ours would be the second.
        if (order.InvoiceCount > 0)
            return Result.Failure<OrderInvoiceDraft>(InvoicingErrors.InvoicedInIkas);

        var plan = PlanOf(
            order,
            settings.OnlineItemName.Trim(),
            laborSharePercent ?? settings.LaborSharePercent!.Value
        );
        if (plan.IsFailure)
            return Result.Failure<OrderInvoiceDraft>(plan.Error);

        return new OrderInvoiceDraft(
            plan.Value,
            BuyerOf(order),
            order.PaymentStatus is IkasPaymentStatuses.Paid,
            order.OrderedAt,
            PaymentOf(order)
        );
    }

    /// <summary>
    /// Gold exempt under 230 split off the workmanship at <paramref name="share"/> — or, at a share of 0, a plain sale
    /// as ikas sells it: the whole total one line, VAT included at the standard rate.
    /// </summary>
    /// <remarks>One name for the whole order, whatever the buyer chose: the products stay in ikas.</remarks>
    private static Result<InvoicePlan> PlanOf(IkasInvoiceSource order, string itemName, decimal share)
    {
        if (share == 0m)
        {
            var sale = StandardPlan.Create(
                order.CurrencyCode,
                TaxSchemes.DefaultVatPercent,
                [
                    new InvoicedItem
                    {
                        Name = itemName,
                        Quantity = 1m,
                        Total = order.TotalFinalPrice,
                    },
                ]
            );
            return sale.IsFailure ? Result.Failure<InvoicePlan>(sale.Error) : sale.Value;
        }

        var split = SpecialBasePlan.Create(
            TaxScheme.GoldExempt,
            order.TotalFinalPrice,
            order.CurrencyCode,
            share,
            TaxSchemes.DefaultVatPercent,
            [new InvoicedItem { Name = itemName, Quantity = 1m }]
        );
        return split.IsFailure ? Result.Failure<InvoicePlan>(split.Error) : split.Value;
    }

    /// <summary>The order as its invoice names it.</summary>
    public static InvoiceSource SourceOf(int tenantId, IkasInvoiceSource order) =>
        InvoiceSource.Order(tenantId, MarketplaceChannel.Ikas, order.Id, order.OrderNumber);

    /// <summary>
    /// Cancelled, refunded, or asked to be, from what a list row carries — which has no lines: an order it lets through
    /// is refused once read whole (<see cref="Prepare"/>).
    /// </summary>
    public static bool IsClosed(string status, string? packageStatus, string? paymentStatus) =>
        IkasPackageStatuses.Closed.Contains(status)
        || (packageStatus is { } parcel && IkasPackageStatuses.Closed.Contains(parcel))
        || paymentStatus is IkasPaymentStatuses.Refunded;

    /// <summary>
    /// Whether the automatic run reads a list row's order whole: paid and nothing of it closed — or closed only in part,
    /// by the closure check's own rule (<see cref="OrderClosureRules"/>, lines included), with the money taken: paid, left
    /// over-paid by a refund in part, or part-paid by a cancel of one of its lines (ikas leaves the order itself
    /// <c>CREATED</c> then). That one is refused as such (<see cref="InvoicingErrors.OrderPartlyClosed"/>), recorded and
    /// its owner told: the part that stands still needs its invoice, from elsewhere, and passed over here nobody would
    /// hear of it.
    /// </summary>
    /// <remarks>
    /// Passed over unread: an order closed whole, or asked to be, which needs no invoice; one over-paid with nothing
    /// closed — paid more than its total, which is the owner's to settle with the buyer before anything is invoiced; and
    /// one part-paid with nothing closed, which is not paid.
    /// </remarks>
    public static bool IsReadByTheRun(IkasOrderChange order)
    {
        if (
            ClosesWhole(order.Status)
            || ClosesWhole(order.PackageStatus)
            || order.PaymentStatus is IkasPaymentStatuses.Refunded
        )
            return false;

        if (OrderClosureRules.Of(order) is { } closure)
            return !closure.IsFull()
                && order.PaymentStatus
                    is IkasPaymentStatuses.Paid
                        or IkasPaymentStatuses.OverPaid
                        or IkasPaymentStatuses.PartiallyPaid;

        return order.PaymentStatus is IkasPaymentStatuses.Paid;
    }

    private static bool ClosesWhole(string? status) =>
        status is not null && IkasPackageStatuses.Closed.Contains(status) && !OrderClosureRules.IsClosedInPart(status);

    /// <summary>
    /// The buyer from the billing address — the shipping one, and the account, filling what it leaves out. A tax number
    /// bills a business: a company by its VKN, or a sole trader by the TCKN they are taxed under, who is a person on the
    /// invoice too. A person without a valid TCKN is GİB's unidentified person.
    /// </summary>
    public static InvoiceBuyer BuyerOf(IkasInvoiceSource order)
    {
        var address = order.BillingAddress ?? order.ShippingAddress;
        var person = PersonName(address, order.Customer);
        var line = string.Join(
            ' ',
            new[] { address?.AddressLine1, address?.AddressLine2 }.Select(l => l.TrimToNull()).OfType<string>()
        );
        var taxNumber = InvoiceBuyer.TaxNumberOf(address?.TaxNumber);
        var identity = taxNumber ?? InvoiceBuyer.PersonIdOf(address?.IdentityNumber);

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

    /// <summary>
    /// How the order was paid, in PayFlex's words. The first payment decides — ikas records one per order but for split
    /// payments, where the card one comes first. Anything this side does not know is DIGER, with ikas's own name for it.
    /// Paid when ikas saw the payment complete; a card taken at checkout has no such moment of its own, and was paid as the
    /// order was placed.
    /// </summary>
    public static OnlinePayment PaymentOf(IkasInvoiceSource order)
    {
        var payment = order.Payments.FirstOrDefault();
        var type = payment?.Type switch
        {
            "CREDIT_CARD" or "DEBIT_CARD" => "KREDIKARTI/BANKAKARTI",
            "CASH_ON_DELIVERY" or "CREDIT_CARD_ON_DELIVERY" => "KAPIDAODEME",
            "MONEY_ORDER" or "BANK_REDIRECT" or "BANK_TRANSFER" => "EFT/HAVALE",
            "APP_PAYMENT" or "WALLET" => "ODEMEARACISI",
            _ => "DIGER",
        };

        return new OnlinePayment(
            type,
            order.PaidAt ?? order.OrderedAt,
            payment?.GatewayName,
            type == "DIGER" ? payment?.Type ?? "Diğer" : null
        );
    }

    /// <summary>The person on the bill, else the account's name split at its last space.</summary>
    private static (string First, string Family, string Joined) PersonName(
        IkasAddressDto? address,
        IkasCustomerDto? customer
    )
    {
        if (address?.FirstName is { } first && address.LastName is { } last)
            return (first, last, $"{first} {last}");

        var full = customer?.FullName ?? $"{address?.FirstName} {address?.LastName}".TrimToNull() ?? "-";
        var (firstName, familyName) = InvoiceParty.SplitName(full);
        return (firstName, familyName, full);
    }
}
