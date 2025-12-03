using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Product entity representing a jewelry item.
/// Implements ITenantEntity for direct tenant isolation (denormalized TenantId for performance).
/// </summary>
public class Product : FullAuditableEntity<int>, ITenantEntity
{
    public string Kod { get; set; } = string.Empty;
    public string Ayar { get; set; } = string.Empty;
    public decimal GR { get; set; }
    public decimal Has { get; set; }
    public string Kategori { get; set; } = string.Empty;
    public decimal Fiyat { get; set; }
    public byte[]? Fotograf { get; set; } // varbinary from database
    public string ShortCode { get; set; } = string.Empty;
    public string Musteri { get; set; } = string.Empty;

    // ============================================================
    // Tenant Relationship (denormalized for performance)
    // ============================================================

    /// <summary>
    /// The tenant this product belongs to (denormalized from Store.TenantId).
    /// </summary>
    public int TenantId { get; set; }

    /// <summary>
    /// Navigation property to the tenant.
    /// </summary>
    public virtual Tenant? Tenant { get; set; }

    // ============================================================
    // Store Relationship
    // ============================================================

    /// <summary>
    /// The store this product belongs to.
    /// </summary>
    public int StoreId { get; set; }

    /// <summary>
    /// Navigation property to the store.
    /// </summary>
    public virtual Store? Store { get; set; }
}
