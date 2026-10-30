namespace KuyumSmart.Domain.Tenants;

/// <summary>
/// Tenant-level settings stored in a dedicated table for extensibility.
/// One-to-one with <see cref="Tenant"/> — every tenant has exactly one row.
/// </summary>
public class TenantSettings : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>
    /// Master switch for tenant-wide public product access.
    /// When false, no products in this tenant are accessible via public short-code URLs.
    /// </summary>
    public bool AllowPublicProducts { get; set; } = true;

    /// <summary>
    /// The currency in which prices are displayed to this tenant's users.
    /// Internal prices are always stored/calculated in TRY; this drives the display conversion.
    /// </summary>
    public DisplayCurrency PreferredCurrency { get; set; } = DisplayCurrency.TRY;

    /// <summary>
    /// Default label type pre-selected when generating product labels.
    /// Null means no preference — UI uses its own default.
    /// </summary>
    public LabelType? DefaultLabelType { get; set; }

    /// <summary>
    /// Default sheet size pre-selected when generating product labels.
    /// Null means no preference — UI uses its own default.
    /// </summary>
    public LabelSheetSize? DefaultLabelSheetSize { get; set; }

    /// <summary>
    /// Tenant-specific ZPL template used when sending RFID labels to a Zebra printer
    /// via Browser Print. Null means the embedded default template is used.
    /// Supported placeholders:
    /// {PRODUCT_CODE}, {MEASUREMENT}, {KARAT}, {WEIGHT}, {BRAND}, {QR_DATA}, {EPC}, {PRINT_COUNT}.
    /// <list type="bullet">
    ///   <item><c>{BRAND}</c> — tenant name in uppercase.</item>
    ///   <item><c>{MEASUREMENT}</c> — ring size, chain length, … empty when the category defines none.
    ///     A template written before this placeholder existed keeps working and simply omits it.</item>
    /// </list>
    /// </summary>
    public string? LabelZplTemplate { get; set; }

    /// <summary>
    /// How far outside the tenant's own figure a seller may close a deal, as a percentage.
    /// </summary>
    /// <remarks>
    /// <para>One number, both directions: selling, the floor is the label less this; buying, the
    /// ceiling is the tenant's standard plus it. Symmetric because a seller has to hold it in their head
    /// — the tenant tells them once, and there is deliberately nothing on the product screen that states
    /// it, because that is the one screen a customer standing at the counter can read.</para>
    ///
    /// <para><b>Zero by default, and zero is a real answer</b>, not an unset one: the tenant's price is
    /// the price and a seller who wants to go under it asks. A tenant that haggles raises it. There is
    /// no "unlimited" — an owner is not bound by this at all, so the value only ever describes what
    /// staff may do.</para>
    ///
    /// <para>Tenant-wide rather than per category: forty numbers cannot be memorised, and looking one
    /// up means printing it, which is what this design exists to avoid.</para>
    /// </remarks>
    public decimal SellerLatitudePercent { get; set; }

    /// <summary>
    /// Whether the tenant's price screens show foreign notes. Off until an admin turns it on over the legal
    /// notice: the ministry counts a screen quoting exchange rates as evidence of unlicensed currency
    /// trade (issue #242).
    /// </summary>
    public bool ShowCurrenciesOnPriceScreens { get; set; }

    /// <summary>When the notice was last accepted. Kept when the switch goes off again — it is the record.</summary>
    public DateTimeOffset? PriceScreenCurrencyConsentAt { get; set; }

    /// <summary>Who accepted it.</summary>
    public int? PriceScreenCurrencyConsentBy { get; set; }

    /// <summary>
    /// Whether the software enforces MASAK for this tenant: identification at the threshold and the freeze-list screening.
    /// On by default. Only the platform turns it off, at the tenant's written request (owner's decision, 20.10.2026).
    /// </summary>
    /// <remarks>Off moves nothing of the law: the obligations stay the tenant's, the software only stops enforcing
    /// them. Nothing recorded while it was on is touched.</remarks>
    public bool ComplianceEnabled { get; set; } = true;

    // ============================================================
    // Foreign Key & Navigation
    // ============================================================

    public int TenantId { get; set; }
    public virtual Tenant Tenant { get; set; } = null!;
}
