using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Domain.Tenants;

/// <summary>
/// Represents a tenant (organization/company) in the multi-tenant SaaS system.
/// Each tenant has isolated data including users, stores, and products.
/// </summary>
public class Tenant : FullAuditableEntity<int>
{
    /// <summary>
    /// Display name of the tenant/organization.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Whether the tenant is currently active.
    /// Inactive tenants cannot access the system.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Optional description or notes about the tenant.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Contact email for the tenant organization.
    /// </summary>
    public string? ContactEmail { get; set; }

    /// <summary>
    /// Contact phone for the tenant organization.
    /// </summary>
    public string? ContactPhone { get; set; }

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
}
