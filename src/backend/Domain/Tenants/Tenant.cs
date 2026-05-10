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
    public string? LogoImageKey { get; set; }

    /// <summary>
    /// When true, this tenant bypasses all subscription enforcement.
    /// VIP tenants receive full access regardless of subscription status (Active, Overdue, Suspended, Inactive).
    /// Managed exclusively by SuperAdmin via PUT /api/admin/tenants/{id}/vip.
    /// </summary>
    public bool IsVip { get; set; }

    // ============================================================
    // Navigation Properties
    // ============================================================

    /// <summary>
    /// Tenant-level settings (display currency, public access, label defaults, etc.).
    /// One-to-one — every tenant has exactly one settings row.
    /// </summary>
    public virtual TenantSettings Settings { get; set; } = null!;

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
    /// The single subscription for this tenant.
    /// Each tenant has exactly ONE subscription for its entire lifetime (enforced by unique index).
    /// Status is computed from periods — never stored.
    /// </summary>
    public virtual Subscription Subscription { get; set; } = null!;
}
