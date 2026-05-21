using KuyumSmart.Domain.TenantCategorySettings;

namespace KuyumSmart.Domain.Products;

public class Category : BaseEntity<int>
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int DisplayOrder { get; set; }

    /// <summary>
    /// The type of physical measurement that applies to products in this category.
    /// Drives the measurement input label and range validation in the product form.
    /// </summary>
    public CategoryMeasurementType MeasurementType { get; set; } = CategoryMeasurementType.None;

    /// <summary>Minimum allowed measurement value for this category. Null means no lower bound.</summary>
    public decimal? MeasurementMin { get; set; }

    /// <summary>Maximum allowed measurement value for this category. Null means no upper bound.</summary>
    public decimal? MeasurementMax { get; set; }

    // ============ NAVIGATION PROPERTIES ============

    public ICollection<Product> Products { get; set; } = [];
    public ICollection<TenantCategorySetting> TenantCategorySettings { get; set; } = [];
}
