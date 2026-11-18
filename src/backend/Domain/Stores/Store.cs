using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Stores;

/// <summary>
/// A branch (şube) of a tenant: where its products are kept and sold.
/// </summary>
public class Store : FullAuditableEntity<int>, ITenantEntity
{
    /// <summary>
    /// Store name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Optional store description.
    /// </summary>
    public string? Description { get; set; }

    // ============================================================
    // Tenant Relationship
    // ============================================================

    /// <summary>
    /// The tenant this store belongs to.
    /// </summary>
    public int TenantId { get; set; }

    /// <summary>
    /// Navigation property to the tenant.
    /// </summary>
    public virtual Tenant? Tenant { get; set; }

    // ============================================================
    // Products Relationship
    // ============================================================

    /// <summary>
    /// Products in this store.
    /// </summary>
    public virtual ICollection<Product> Products { get; set; } = [];
}
