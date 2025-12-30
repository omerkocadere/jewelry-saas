using KuyumSmart.Domain.TenantCategorySettings;

namespace KuyumSmart.Domain.Products;

public class Category : BaseEntity<int>
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal DefaultProfitMargin { get; set; }
    public int DisplayOrder { get; set; }

    // ============ NAVIGATION PROPERTIES ============

    public ICollection<Product> Products { get; set; } = new List<Product>();
    public ICollection<TenantCategorySetting> TenantCategorySettings { get; set; } = [];
}
