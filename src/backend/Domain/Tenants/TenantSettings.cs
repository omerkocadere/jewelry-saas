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

    // ============================================================
    // Foreign Key & Navigation
    // ============================================================

    public int TenantId { get; set; }
    public virtual Tenant Tenant { get; set; } = null!;
}
