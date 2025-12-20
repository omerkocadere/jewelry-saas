namespace KuyumSmart.Application.Products.TenantCategorySettings;

/// <summary>
/// DTO for tenant-specific category profit margin overrides.
/// Contains the effective profit margin for a category within a tenant's context.
/// </summary>
public sealed record TenantCategorySettingDto
{
    /// <summary>
    /// The category identifier.
    /// </summary>
    public int CategoryId { get; init; }

    /// <summary>
    /// The tenant-specific profit margin override for this category.
    /// If null, the category's default profit margin should be used.
    /// </summary>
    public decimal? ProfitMargin { get; init; }
}
