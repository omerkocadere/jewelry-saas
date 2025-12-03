using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Stores;

/// <summary>
/// Store entity representing a jewelry shop.
/// Belongs to a tenant and contains products.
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

    /// <summary>
    /// Store address.
    /// </summary>
    public string? Address { get; set; }

    /// <summary>
    /// Store phone number.
    /// </summary>
    public string? Phone { get; set; }

    /// <summary>
    /// Whether the store is currently active.
    /// </summary>
    public bool IsActive { get; set; } = true;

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
