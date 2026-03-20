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
    /// Scale (tartı) weight in grams — the physical weight shown on the jeweler's scale.
    /// This is the informational weight: shown on labels, visible to customers.
    /// All price and purity calculations use <see cref="NetWeight"/> instead.
    /// </summary>
    public decimal GrossWeight { get; set; }

    /// <summary>
    /// Net weight in grams used for all calculations (price, pure-gold grams, reports).
    /// By default equals <see cref="GrossWeight"/>; can be overridden by the user when
    /// the net billable weight differs from the scale reading (e.g. stone-subtracted weight).
    /// </summary>
    public decimal NetWeight { get; set; }

    /// <summary>
    /// Workmanship rate (işçilik katsayısı) added on top of the fineness coefficient for the selected karat.
    /// Dimensionless coefficient stored in the database. Range: 0 to &lt;100.
    /// Example: 15.001 for a 14K product.
    /// Computed Cost = WorkmanshipRate + KaratFineness.GetFineness(Purity).
    /// </summary>
    public decimal WorkmanshipRate { get; set; }

    /// <summary>
    /// Profit margin percentage applied to the product.
    /// Must be greater than 0.
    /// Example: 15.00 means 15% markup.
    /// Price = (WorkmanshipRate + KaratFineness.GetFineness(Purity)) * NetWeight * GoldPrice * (1 + ProfitMargin/100)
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
