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

    // ============================================================
    // Foreign Key & Navigation
    // ============================================================

    public int TenantId { get; set; }
    public virtual Tenant Tenant { get; set; } = null!;
}
