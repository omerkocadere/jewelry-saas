using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>A claimed invoice put into PayFlex's terms — and, outside live invoicing, made harmless.</summary>
/// <remarks>
/// <para><b>A test invoice reaches no real person.</b> It is never e-mailed or texted, and anyone a TCKN names — a
/// person, or a sole trader billed under one — is replaced by GİB's unidentified person ("TEST ALICI", 11111111111) with
/// only the city and district kept: the test environment is PayFlex's, not ours, and a TCKN has no business there. A
/// company's VKN is a legal person's, not personal data, and goes as it is: the e-Fatura path is tested against its real
/// registration.</para>
/// <para>Pure: what it builds depends on its arguments alone.</para>
/// </remarks>
public static class PayFlexInvoiceComposer
{
    /// <param name="invoice">The claim: it carries the kind, the figures, and the seller and carrier as they were claimed.</param>
    /// <param name="draft">What the claim does not keep: the buyer, when the sale was made, and how an online order was paid.</param>
    /// <exception cref="InvalidOperationException">
    /// The account has no prefix for this invoice. The issuer refuses such an invoice before it claims it, so reaching
    /// here without one is a bug, not a sale to refuse.
    /// </exception>
    public static PayFlexInvoice Compose(
        Invoice invoice,
        InvoiceDraft draft,
        PayFlexAccount account,
        string? receiverAlias,
        DateTimeOffset now
    )
    {
        var live = account.Environment == PayFlexEnvironment.Live;
        var buyer = BuyerFor(draft.Buyer, account.Environment);
        var prefix =
            account.PrefixFor(invoice.Kind, invoice.SourceKind)
            ?? throw new InvalidOperationException(
                $"The PayFlex account has no {invoice.Kind} prefix for a {invoice.SourceKind} invoice."
            );

        return new PayFlexInvoice(
            invoice.TrackNumber,
            invoice.Kind,
            invoice.SourceKind,
            prefix,
            account.SenderAliasFor(invoice.Kind),
            invoice.Kind == InvoiceKind.EInvoice ? receiverAlias : null,
            now,
            invoice.NumberOnInvoice,
            draft.SoldAt,
            invoice.Seller,
            buyer,
            invoice.Kind == InvoiceKind.EArchive && draft.Payment is { } payment
                ? OnlineSaleOf(payment, invoice.Seller, invoice.Carrier, now)
                : null,
            invoice.Plan,
            SendByEmail: live && buyer.Email is not null
        );
    }

    /// <summary>
    /// The buyer as PayFlex hears of them in <paramref name="environment"/> — from the first question, whether they take
    /// e-Fatura, to the invoice itself: as they are for a live one, anyone a TCKN names replaced for a test one.
    /// </summary>
    public static InvoiceBuyer BuyerFor(InvoiceBuyer buyer, PayFlexEnvironment environment) =>
        environment == PayFlexEnvironment.Live || !buyer.IsPerson ? buyer : StandIn(buyer);

    /// <summary>
    /// Whether the buyer's invoice may come out an e-Fatura in <paramref name="mode"/> — the one answer the issue, the
    /// preview and the dialog's hint all read. Through PayFlex: whoever it hears of by a number, asked about at the issue
    /// (live, a person under their TCKN as much as a company; in the test environment, nobody a TCKN names, who is a
    /// stand-in there). The demo asks nobody, and takes a company as registered.
    /// </summary>
    public static bool MayTakeEInvoice(InvoiceBuyer buyer, InvoicingMode mode) =>
        InvoicingSettings.EnvironmentOf(mode) is { } environment
            ? BuyerFor(buyer, environment).IsIdentified
            : buyer.IsCompany;

    /// <summary>GİB's unidentified person in place of a real one: only where they are stays.</summary>
    public static InvoiceBuyer StandIn(InvoiceBuyer person) =>
        new(
            InvoiceBuyer.UnidentifiedPerson,
            Title: null,
            "TEST",
            "ALICI",
            TaxOffice: null,
            "-",
            person.District,
            person.City,
            person.Country,
            Email: null,
            Phone: null
        );

    /// <summary>The internet sale an online order's e-Arşiv invoice describes: the seller's site, the payment, and the carrier.</summary>
    private static OnlineSale OnlineSaleOf(
        OnlinePayment payment,
        SellerIdentity seller,
        ShippingCarrier carrier,
        DateTimeOffset shippedAt
    ) =>
        new(
            seller.WebAddress,
            payment.PaymentType,
            payment.PaymentDate,
            payment.PaymentAgent,
            payment.OtherExplanation,
            carrier,
            shippedAt
        );
}
