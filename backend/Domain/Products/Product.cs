using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Product entity representing a jewelry item.
/// Implements ITenantEntity for direct tenant isolation (denormalized TenantId for performance).
/// </summary>
public class Product : FullAuditableEntity<int>, ITenantEntity
{
    /// <summary>
    /// Product code/SKU identifier.
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gold purity/karat (e.g., "14K", "18K", "22K").
    /// </summary>
    public string Purity { get; set; } = string.Empty;

    /// <summary>
    /// Total weight in grams.
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Pure gold weight in grams (fine weight).
    /// </summary>
    public decimal PureWeight { get; set; }

    /// <summary>
    /// Product category (e.g., "Ring", "Necklace", "Bracelet").
    /// </summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// Unit price (base price before exchange rate multiplication).
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Product image as binary data.
    /// </summary>
    public byte[]? Image { get; set; }

    /// <summary>
    /// Unique short code for quick product lookup.
    /// </summary>
    public string ShortCode { get; set; } = string.Empty;

    /// <summary>
    /// Product description/notes.
    /// </summary>
    public string Description { get; set; } = string.Empty;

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
