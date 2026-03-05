using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Domain.Tenants;

/// <summary>
/// Represents a tenant (organization/company) in the multi-tenant SaaS system.
/// Each tenant has isolated data including users, stores, and products.
/// </summary>
public class Tenant : FullAuditableEntity<int>
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public bool AllowPublicProducts { get; set; } = true;
    public string? LogoImageKey { get; set; }

    /// <summary>
    /// The currency in which prices are displayed to this tenant's users.
    /// Internal prices are always stored/calculated in TRY; this drives the display conversion.
    /// </summary>
    public DisplayCurrency PreferredCurrency { get; set; } = DisplayCurrency.TRY;

    // ============================================================
    // Navigation Properties
    // ============================================================

    /// <summary>
    /// Users belonging to this tenant.
    /// Note: Configured as IUser in Domain, mapped to ApplicationUser in EF configuration.
    /// Nullable in EF because it may not be loaded (lazy/explicit loading).
    /// </summary>
    public virtual ICollection<IUser> Users { get; set; } = [];

    /// <summary>
    /// Stores belonging to this tenant.
    /// </summary>
    public virtual ICollection<Store> Stores { get; set; } = [];

    /// <summary>
    /// Subscriptions for this tenant (historical + active).
    /// A tenant can have MULTIPLE subscriptions over time (reactivation support).
    /// But only ONE ACTIVE subscription (EndedAt=null) at a time - enforced by partial unique index.
    /// </summary>
    public virtual ICollection<Subscription> Subscriptions { get; set; } = [];
}
