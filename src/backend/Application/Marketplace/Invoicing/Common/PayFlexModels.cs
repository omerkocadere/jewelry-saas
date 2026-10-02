using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>A PayFlex account with its password opened, on its way to one call.</summary>
public sealed record PayFlexCredentials(PayFlexEnvironment Environment, long InstitutionId, string Username, string Password)
{
    /// <summary>Never the password: a record prints every member, and one of these in a log line would leak it.</summary>
    public override string ToString() =>
        $"PayFlexCredentials {{ Environment = {Environment}, InstitutionId = {InstitutionId}, Username = {Username} }}";
}

/// <summary>PayFlex's answer codes that mean the account is wrong, not the invoice — whatever call they come back on.</summary>
public static class PayFlexCodes
{
    /// <summary>
    /// Wrong institution, user name or password: <c>0006</c> in the vendor document; <c>1375</c> "Girdiğiniz bilgiler
    /// hatalıdır." from the live service (2026-10-01).
    /// </summary>
    public static readonly IReadOnlySet<string> WrongCredentials = new HashSet<string>(StringComparer.Ordinal) { "0006", "1375" };

    /// <summary>"Belge ön eki bulunamadı." — no such invoice prefix for the institution (live service, 2026-10-01).</summary>
    public const string UnknownPrefix = "1388";

    /// <summary>
    /// Every code that blames the account rather than the invoice. An order refused with one is no fault of its own: the
    /// automatic run tries it again once the account is fixed.
    /// </summary>
    public static readonly IReadOnlySet<string> AccountFault = new HashSet<string>(WrongCredentials, StringComparer.Ordinal)
    {
        UnknownPrefix,
    };
}

/// <summary>What became of an invoice at PayFlex, as far as it can tell us.</summary>
public enum PayFlexOutcome
{
    /// <summary>No answer — the call did not get through, or ran out of time. The invoice may exist.</summary>
    Unknown = 1,

    /// <summary>PayFlex has no invoice under this track number: the attempt never arrived.</summary>
    NotFound = 2,

    /// <summary>Accepted, and on its way to the buyer (or GİB's report).</summary>
    Accepted = 3,

    /// <summary>Delivered: the invoice exists.</summary>
    Delivered = 4,

    /// <summary>Refused for good — the data has to change before another attempt.</summary>
    Refused = 5,
}

/// <summary>What PayFlex answered about one invoice — to a send, or to a question about it.</summary>
/// <param name="Code">PayFlex's response or status code, when it gave one.</param>
/// <param name="Reason">PayFlex's own words — may carry the buyer's identity number, so it is masked before it is kept.</param>
public sealed record PayFlexAnswer(
    PayFlexOutcome Outcome,
    string? InvoiceNumber = null,
    long? ReferenceNumber = null,
    string? ViewUrl = null,
    string? Code = null,
    string? Reason = null
);

/// <summary>The buyer as an invoice names them.</summary>
/// <param name="IdentityNumber">
/// A company's VKN, or a TCKN — a person's own, or the one a sole trader is taxed under; 11111111111 for a person who gave
/// none.
/// </param>
/// <param name="Title">The business billed, by its title — a company, or a sole trader. Null for a person buying as themselves.</param>
/// <param name="FirstName">The person: the buyer, or the sole trader a TCKN names behind the title.</param>
/// <param name="FamilyName">The person's family name, "-" when there is none.</param>
public sealed record InvoiceBuyer(
    string IdentityNumber,
    string? Title,
    string FirstName,
    string FamilyName,
    string? TaxOffice,
    string AddressLine,
    string District,
    string City,
    string Country,
    string? Email,
    string? Phone
)
{
    /// <summary>GİB's identity number for a person who gave none.</summary>
    public const string UnidentifiedPerson = "11111111111";

    /// <summary>Billed as a business, to a tax number: an e-Fatura if it is registered for one, else e-Arşiv.</summary>
    public bool IsCompany => Title is not null;

    /// <summary>
    /// Named by a TCKN, and so a person on the invoice whatever title they bill under — UBL-TR wants a TCKN party's first
    /// and family name, and the number is personal data.
    /// </summary>
    public bool IsPerson => InvoiceParty.IsPerson(IdentityNumber);

    /// <summary>Who the invoice is addressed to.</summary>
    public string DisplayName => Title ?? $"{FirstName} {FamilyName}";
}

/// <summary>How an internet sale was paid — an e-Arşiv invoice for an online order must say.</summary>
/// <param name="PaymentType">One of PayFlex's: KREDIKARTI/BANKAKARTI, EFT/HAVALE, KAPIDAODEME, ODEMEARACISI, DIGER.</param>
/// <param name="PaymentAgent">The payment intermediary, when there is one.</param>
/// <param name="OtherExplanation">What "DIGER" was — PayFlex requires it with that payment type.</param>
/// <param name="Carrier">Who carried the goods — required: PayFlex refuses an internet sale without it.</param>
/// <param name="ShippedAt">When the goods went out with the invoice.</param>
public sealed record OnlineSale(
    string WebAddress,
    string PaymentType,
    DateTimeOffset PaymentDate,
    string? PaymentAgent,
    string? OtherExplanation,
    ShippingCarrier Carrier,
    DateTimeOffset ShippedAt
);

/// <summary>An invoice ready for PayFlex — everything <c>SendInvoices</c> needs, in our terms.</summary>
/// <param name="TrackNumber">This attempt's own number, sent as the ETTN too.</param>
/// <param name="Prefix">The three letters the invoice number starts with — the e-Arşiv or the e-Fatura one.</param>
/// <param name="ReceiverAlias">The buyer's e-Fatura mailbox. Null for e-Arşiv.</param>
/// <param name="Plan">The figures — the gold and the workmanship lines — and the products named in the invoice's note.</param>
/// <param name="SendByEmail">
/// e-Arşiv delivery by e-mail to <see cref="InvoiceBuyer.Email"/>. False outside live invoicing: a test invoice is
/// never delivered to a real person.
/// </param>
public sealed record PayFlexInvoice(
    Guid TrackNumber,
    InvoiceKind Kind,
    string Prefix,
    string SenderAlias,
    string? ReceiverAlias,
    DateTimeOffset IssuedAt,
    string OrderNumber,
    DateTimeOffset OrderedAt,
    SellerIdentity Seller,
    InvoiceBuyer Buyer,
    OnlineSale? OnlineSale,
    SpecialBasePlan Plan,
    bool SendByEmail
);
