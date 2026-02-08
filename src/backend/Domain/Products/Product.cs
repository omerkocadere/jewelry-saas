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
    /// Gold karat value (8K, 10K, 14K, 18K, 22K, 24K).
    /// </summary>
    public Karat Purity { get; set; }

    /// <summary>
    /// Total weight in grams.
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Product cost as milyem (fineness) in decimal format (0.000-1.000).
    /// Must be greater than or equal to the karat's minimum fineness.
    /// Example: For 14K product, Cost must be >= 0.585
    /// </summary>
    public decimal Cost { get; set; }

    /// <summary>
    /// Profit margin percentage applied to the product.
    /// Must be greater than 0.
    /// Example: 15.00 means 15% markup.
    /// Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
    /// </summary>
    public decimal ProfitMargin { get; set; }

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
