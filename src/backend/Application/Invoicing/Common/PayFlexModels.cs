using System.Globalization;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>A PayFlex account with its password opened, on its way to one call.</summary>
public sealed record PayFlexCredentials(
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string Password
)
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
    public static readonly IReadOnlySet<string> WrongCredentials = new HashSet<string>(StringComparer.Ordinal)
    {
        "0006",
        "1375",
    };

    /// <summary>"Belge ön eki bulunamadı." — no such invoice prefix for the institution (live service, 2026-10-01).</summary>
    public const string UnknownPrefix = "1388";

    /// <summary>
    /// The send's sender unit is not one the institution has for the invoice's kind. Ours, not PayFlex's: PayFlex answers
    /// <c>1050</c> "Kontrol başarısız. Gönderici Etiketi hatalı girilmiştir." (live service, 2026-10-16), and 1050 is
    /// also its code for a fault in the invoice itself ("vergi muafiyeti girilmelidir") — only its words tell them apart.
    /// </summary>
    public const string SenderUnitRefused = "1050-SenderUnit";

    /// <summary>Envelope status 26, <c>SenderPermissionNotExists</c>: the sender unit may not send this envelope.</summary>
    public const string SenderPermissionMissing = "E26";

    /// <summary>Codes that blame the account's sender unit for the invoice's kind.</summary>
    public static readonly IReadOnlySet<string> SenderUnit = new HashSet<string>(StringComparer.Ordinal)
    {
        SenderUnitRefused,
        SenderPermissionMissing,
    };

    /// <summary>
    /// Every code that blames the account rather than the invoice. An order refused with one is no fault of its own: the
    /// automatic run tries it again once the account is fixed.
    /// </summary>
    public static readonly IReadOnlySet<string> AccountFault = new HashSet<string>(
        [.. WrongCredentials, UnknownPrefix, .. SenderUnit],
        StringComparer.Ordinal
    );

    /// <summary>"Kontrol başarısız." — a field of the send failed PayFlex's checks; its words say which.</summary>
    private const string InvalidField = "1050";

    /// <summary>What an <see cref="InvalidField"/> refusal says when the field is the sender unit.</summary>
    private const string SenderUnitWords = "Gönderici Etiketi";

    /// <summary>PayFlex writes in Turkish, in whatever case: "GÖNDERİCİ ETİKETİ" is the same words.</summary>
    private static readonly CompareInfo Turkish = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

    /// <summary>
    /// The code a refused send is kept under: PayFlex's own, or ours where one code of its covers faults of different
    /// owners and only its words tell whose this one is.
    /// </summary>
    public static string? OfRefusal(string? code, string? reason) =>
        code == InvalidField
        && reason is not null
        && Turkish.IndexOf(reason, SenderUnitWords, CompareOptions.IgnoreCase) >= 0
            ? SenderUnitRefused
            : code;

    /// <summary>
    /// Our code for an envelope state PayFlex reports by its number (<c>EnvelopeStatus</c>) rather than a code: "E" and
    /// the number, so it never reads as one of PayFlex's codes.
    /// </summary>
    public static string OfEnvelope(int status) => $"{EnvelopeMark}{status}";

    private const string EnvelopeMark = "E";

    /// <summary>
    /// A refusal's code as PayFlex itself gave it, the one a screen may show as PayFlex's: ours mapped back to its own, an
    /// envelope state to its number.
    /// </summary>
    public static string AsGiven(string code)
    {
        if (code == SenderUnitRefused)
            return InvalidField;
        return code.StartsWith(EnvelopeMark, StringComparison.Ordinal) && int.TryParse(code.AsSpan(1), out var status)
            ? status.ToString(CultureInfo.InvariantCulture)
            : code;
    }

    /// <summary>
    /// What a refusal kept under <paramref name="code"/> (<see cref="OfRefusal"/>) tells the owner, at the send and at the
    /// preview alike. A code that blames the account — the password, a prefix, a sender unit — is the account's fault, and
    /// says so: no invoice of the tenant's would fare better until it is fixed. Anything else is PayFlex's own words,
    /// any identity number in them masked.
    /// </summary>
    public static Error ErrorOf(string? code, string? reason, string senderAlias, string prefix) =>
        code switch
        {
            not null when WrongCredentials.Contains(code) => InvoicingErrors.PayFlexCredentialsRejected,
            not null when SenderUnit.Contains(code) => InvoicingErrors.PayFlexSenderUnitRejected(senderAlias),
            UnknownPrefix => InvoicingErrors.PayFlexUnknownPrefix(prefix),
            _ => InvoicingErrors.PayFlexRejected(reason is null ? code ?? "-" : Invoice.Masked(reason)),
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
/// <param name="Code">
/// PayFlex's response code, when it gave one — or ours where its own does not say enough: an envelope state
/// (<see cref="PayFlexCodes.OfEnvelope"/>), a refusal whose words alone say whose fault it is
/// (<see cref="PayFlexCodes.OfRefusal"/>). <see cref="PayFlexCodes.AsGiven"/> turns it back into PayFlex's.
/// </param>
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

    /// <summary>
    /// The number a business is billed to, out of what was typed for it: a VKN (10 digits), or the TCKN (11) a sole
    /// trader is taxed under. Null when what was typed could be neither.
    /// </summary>
    /// <remarks>
    /// One reading for a customer's card and an order's billing address alike: a fiş and an online order made out to
    /// the same company must be billed to the same number, and a second copy is the one that forgets the sole trader.
    /// </remarks>
    public static string? TaxNumberOf(string? typed) =>
        typed.DigitsOnly() is { Length: 10 or 11 } number ? number : null;

    /// <summary>
    /// The number a person is named by: their TCKN when what was typed is one (11 digits), and
    /// <see cref="UnidentifiedPerson"/> otherwise. Nobody is made to give one, so this never refuses.
    /// </summary>
    public static string PersonIdOf(string? typed) =>
        typed.DigitsOnly() is { Length: 11 } tckn ? tckn : UnidentifiedPerson;

    /// <summary>Billed as a business, to a tax number.</summary>
    public bool IsCompany => Title is not null;

    /// <summary>
    /// Named by a number GİB knows — a company's VKN, or a person's TCKN — and so possibly registered for e-Fatura, which
    /// only GİB's list can say: a person or a sole trader can be as much as a company. Whoever gave no number has no
    /// mailbox, and is billed an e-Arşiv.
    /// </summary>
    public bool IsIdentified => IdentityNumber != UnidentifiedPerson;

    /// <summary>
    /// Named by a TCKN, and so a person on the invoice whatever title they bill under — UBL-TR wants a TCKN party's first
    /// and family name, and the number is personal data.
    /// </summary>
    public bool IsPerson => InvoiceParty.IsPerson(IdentityNumber);

    /// <summary>Who the invoice is addressed to.</summary>
    public string DisplayName => Title ?? $"{FirstName} {FamilyName}";
}

/// <summary>
/// What an e-Arşiv invoice for an internet sale has to say beyond the sale itself: the site, how it was paid, and who
/// carried the goods.
/// </summary>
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

/// <summary>The three prefixes of a PayFlex account as its owner types them, before PayFlex has confirmed any.</summary>
/// <param name="OnlineEArchive">For the e-Arşiv invoices of online orders — an internet-sale prefix. Null when the tenant has none.</param>
/// <param name="CounterEArchive">For the e-Arşiv invoices of counter sales — a normal-sale prefix. Null when the tenant has none.</param>
/// <param name="EInvoice">For e-Fatura invoices, wherever the sale was made.</param>
public sealed record PayFlexPrefixes(string? OnlineEArchive, string? CounterEArchive, string EInvoice);

/// <summary>An invoice ready for PayFlex — everything <c>SendInvoices</c> needs, in our terms.</summary>
/// <param name="TrackNumber">This attempt's own number, sent as the ETTN too.</param>
/// <param name="Source">Where the sale was made: it decides what the invoice refers to — an order, or a fiş.</param>
/// <param name="Prefix">The three letters the invoice number starts with — the e-Fatura one, or the e-Arşiv one for where it was sold.</param>
/// <param name="ReceiverAlias">The buyer's e-Fatura mailbox. Null for e-Arşiv.</param>
/// <param name="NumberOnInvoice">The sale as the invoice names it: an order by its channel and number (<c>ikas-4545</c>), a fiş by its number.</param>
/// <param name="SoldAt">When the order was placed, or the fiş rung up.</param>
/// <param name="OnlineSale">Set on the e-Arşiv invoice of an online order, and on no other: its absence is a normal sale.</param>
/// <param name="Plan">The figures, the lines they make, and what was sold.</param>
/// <param name="SendByEmail">
/// e-Arşiv delivery by e-mail to <see cref="InvoiceBuyer.Email"/>. False outside live invoicing: a test invoice is
/// never delivered to a real person.
/// </param>
public sealed record PayFlexInvoice(
    Guid TrackNumber,
    InvoiceKind Kind,
    InvoiceSourceKind Source,
    string Prefix,
    string SenderAlias,
    string? ReceiverAlias,
    DateTimeOffset IssuedAt,
    string NumberOnInvoice,
    DateTimeOffset SoldAt,
    SellerIdentity Seller,
    InvoiceBuyer Buyer,
    OnlineSale? OnlineSale,
    InvoicePlan Plan,
    bool SendByEmail
);
