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
    public string? Purity { get; set; } = string.Empty;

    /// <summary>
    /// Total weight in grams.
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Pure gold weight in grams (fine weight). HAS
    /// </summary>
    public decimal? PureWeight { get; set; }
    public decimal SellingWeight { get; set; }
    public ProductState State { get; set; } = ProductState.Draft;
    public DateTimeOffset? TrashedAt { get; set; }
    public bool IsPublic { get; set; } = true;
    public string ShortCode { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int TenantId { get; set; }
    public virtual Tenant? Tenant { get; set; }
    public int StoreId { get; set; }
    public virtual Store? Store { get; set; }
    public int CategoryId { get; set; }
    public virtual Category? Category { get; set; }
    public virtual ICollection<ProductImage> Images { get; set; } = [];
}
