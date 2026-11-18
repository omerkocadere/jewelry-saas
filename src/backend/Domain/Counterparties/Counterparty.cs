using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Domain.Counterparties;

/// <summary>
/// A person or company the tenant deals with.
/// </summary>
/// <remarks>
/// <para>The contact card. Everything that accumulates around it lives in its own table — the
/// running account, the recurring dates, the measurements, the conversations, the tags — because
/// each is a list, and a card with five embedded lists is a card nobody can query.</para>
///
/// <para>A <see cref="CurrentAccounts.CurrentAccount"/> is opened with every customer, one to one.
/// It is not created lazily on the first debt: the POS has to be able to check a risk limit before
/// there is any history to check it against.</para>
/// </remarks>
public class Counterparty : FullAuditableEntity<int>, ITenantEntity
{
    public const int FullNameMaxLength = 200;

    public int TenantId { get; set; }

    /// <summary>Person's full name, or the company's trading name.</summary>
    public string FullName
    {
        get;
        set
        {
            field = value;
            NameSearchKey = NameSearchKeyOf(value);
        }
    } = string.Empty;

    /// <summary>
    /// <see cref="FullName"/> as the search box reads it, case and marks aside (<see cref="NameSearchKeyOf"/>): "yilmaz",
    /// "YILMAZ" and "Yılmaz" all find Ahmet Yılmaz. Kept with every change of the name.
    /// </summary>
    public string NameSearchKey { get; private set; } = string.Empty;

    public CounterpartyType Type { get; set; }

    /// <summary>
    /// Whether the tenant sells to this card or buys its goods from it. See <see cref="CounterpartyRole"/>
    /// for why a supplier is a card rather than an entity of its own.
    /// </summary>
    public CounterpartyRole Role { get; set; }

    /// <summary>Also the WhatsApp number — the counter's usual way of reaching someone.</summary>
    public string? PhoneNumber { get; set; }

    public string? Email { get; set; }

    /// <summary>TC Kimlik No. Needed by the invoice layer for an individual.</summary>
    public string? NationalId { get; set; }

    /// <summary>Vergi numarası. Needed by the invoice layer for a company.</summary>
    public string? TaxNumber { get; set; }

    public string? TaxOffice { get; set; }

    public string? Address { get; set; }

    public string? City { get; set; }

    /// <summary>Free text. Recorded conversations go to <see cref="CounterpartyNote"/> instead.</summary>
    public string? Notes { get; set; }

    // ── Identification (MASAK) ────────────────────────────────────────────────

    /// <summary>A person's identification beyond the card's own fields. See <see cref="IdentityDetails"/>.</summary>
    public IdentityDetails Identity { get; set; } = new();

    /// <summary>A company's ticaret sicil numarası (md. 7/1).</summary>
    public string? TradeRegistryNumber { get; set; }

    /// <summary>A company's faaliyet konusu (md. 7/1).</summary>
    public string? ActivitySubject { get; set; }

    /// <summary>Who acts for a company card. Empty on a person's card.</summary>
    public RepresentativeIdentity Representative { get; set; } = new();

    // ── KVKK ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// Whether the customer agreed to marketing contact.
    /// </summary>
    /// <remarks>
    /// Turkish law requires it before any campaign message. Enforced <b>in the query</b> that builds
    /// a contact list, never by hiding a button — a UI control is not a legal boundary.
    /// </remarks>
    public bool MarketingConsent { get; set; }

    /// <summary>When consent was given, so the tenant can show what it relied on.</summary>
    public DateTimeOffset? MarketingConsentAt { get; set; }

    // ── Relationships ─────────────────────────────────────────────────────────

    public virtual CurrentAccount? CurrentAccount { get; set; }

    public virtual ICollection<CounterpartySpecialDate> SpecialDates { get; set; } = [];

    public virtual ICollection<CounterpartyMeasurement> Measurements { get; set; } = [];

    public virtual ICollection<CounterpartyNote> CounterpartyNotes { get; set; } = [];

    public virtual ICollection<CounterpartyTagLink> TagLinks { get; set; } = [];

    /// <summary>
    /// A name, or a typed term, as <see cref="NameSearchKey"/> holds it: <see cref="TextFolding.FoldDiacritics"/>, clipped
    /// to the name's length.
    /// </summary>
    /// <remarks>The clip is for a script whose letters come apart into more than one (a Hangul syllable into its jamo).</remarks>
    public static string NameSearchKeyOf(string name)
    {
        var folded = name.FoldDiacritics();
        return folded.Length > FullNameMaxLength ? folded[..FullNameMaxLength] : folded;
    }
}
