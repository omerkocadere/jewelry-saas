using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.TenantCategorySettings;

public class TenantCategorySetting : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int CategoryId { get; set; }
    public decimal ProfitMargin { get; set; }

    /// <summary>
    /// Default pricing mode pre-filled when a product is created for this category.
    /// This is a hint only — users can override it per product.
    /// </summary>
    public PricingMode DefaultPricingMode { get; set; } = PricingMode.MetalRate;

    // ============ NAVIGATION PROPERTIES ============
    public Tenant? Tenant { get; set; }
    public Category? Category { get; set; }
}
