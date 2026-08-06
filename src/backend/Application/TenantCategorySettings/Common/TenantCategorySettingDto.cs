using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.TenantCategorySettings.Common;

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
    /// The tenant's profit margin for this category. Always present: a row only exists once the
    /// tenant has set one, and <see cref="Domain.TenantCategorySettings.TenantCategorySetting.ProfitMargin"/>
    /// is a non-nullable decimal. Categories carry no margin of their own, so a missing row means
    /// "no override", not "inherit a default" — the absence is the whole signal.
    /// </summary>
    public decimal ProfitMargin { get; init; }

    /// <summary>
    /// The default pricing mode for products in this category.
    /// </summary>
    public PricingMode DefaultPricingMode { get; init; }
}
