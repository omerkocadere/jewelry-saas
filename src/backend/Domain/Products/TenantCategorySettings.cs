using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Represents tenant-specific profit margin overrides for jewelry categories.
/// Allows each tenant (jewelry store) to customize pricing strategy independently
/// while maintaining global category defaults as fallback values.
/// </summary>
/// <remarks>
/// <para>
/// <b>Purpose:</b>
/// Different jewelry stores have different pricing strategies based on their target market,
/// location, brand positioning, and operational costs. This entity enables per-tenant
/// profit margin customization without creating tenant-specific category catalogs.
/// </para>
///
/// <para>
/// <b>Business Scenario Example:</b>
/// <list type="bullet">
///   <item>
///     <description>
///       <b>Luxury Boutique (Tenant A):</b> Sets 28% margin on rings for premium positioning
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Wholesale Jeweler (Tenant B):</b> Sets 15% margin on rings for volume sales
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Standard Store (Tenant C):</b> No override, uses category default 22% margin
///     </description>
///   </item>
/// </list>
/// </para>
///
/// <para>
/// <b>Profit Margin Resolution Hierarchy:</b>
/// When calculating product selling price, the system checks margins in this order:
/// <list type="number">
///   <item><description><b>Product.ProfitMargin</b> - Highest priority, specific to individual product</description></item>
///   <item><description><b>TenantCategorySettings.ProfitMargin</b> - THIS ENTITY - Tenant's category-wide override</description></item>
///   <item><description><b>Category.DefaultProfitMargin</b> - Fallback if no overrides exist</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Multi-Tenancy Design:</b>
/// This entity bridges the global Category table (shared across all tenants) with
/// tenant-specific pricing. Each tenant can have at most ONE override per category,
/// enforced via unique constraint on (TenantId, CategoryId).
/// </para>
///
/// <para>
/// <b>Audit Trail:</b>
/// Extends <see cref="BaseAuditableEntity{T}"/> to track when tenants change their
/// pricing strategy. Critical for financial audits, price change history, and
/// regulatory compliance in jewelry retail.
/// </para>
///
/// <para>
/// <b>Soft Delete:</b>
/// Supports soft deletion (IsDeleted flag) to preserve historical pricing data
/// when tenants remove custom overrides. Deleted settings are excluded from
/// active profit margin calculations but retained for reporting.
/// </para>
/// </remarks>
/// <example>
/// Creating a tenant-specific category margin override:
/// <code>
/// var tenantOverride = new TenantCategorySettings
/// {
///     TenantId = 5,
///     CategoryId = 1, // Yüzük (Ring)
///     ProfitMargin = 25.0m // 25% instead of category default 22%
/// };
/// context.TenantCategorySettings.Add(tenantOverride);
/// await context.SaveChangesAsync();
/// </code>
///
/// Querying effective margin for a tenant-category combination:
/// <code>
/// var effectiveMargin = await context.TenantCategorySettings
///     .Where(tcs => tcs.TenantId == tenantId && tcs.CategoryId == categoryId)
///     .Select(tcs => tcs.ProfitMargin)
///     .FirstOrDefaultAsync()
///     ?? await context.Categories
///         .Where(c => c.Id == categoryId)
///         .Select(c => c.DefaultProfitMargin)
///         .FirstOrDefaultAsync();
/// </code>
///
/// Bulk updating tenant margins for multiple categories:
/// <code>
/// var margins = new Dictionary&lt;int, decimal&gt;
/// {
///     [1] = 24.0m, // Yüzük
///     [2] = 21.0m, // Kolye
///     [3] = 19.0m  // Bilezik
/// };
///
/// foreach (var (categoryId, margin) in margins)
/// {
///     var setting = await context.TenantCategorySettings
///         .FirstOrDefaultAsync(tcs => tcs.TenantId == tenantId && tcs.CategoryId == categoryId);
///
///     if (setting == null)
///     {
///         setting = new TenantCategorySettings
///         {
///             TenantId = tenantId,
///             CategoryId = categoryId,
///             ProfitMargin = margin
///         };
///         context.TenantCategorySettings.Add(setting);
///     }
///     else
///     {
///         setting.ProfitMargin = margin;
///     }
/// }
/// await context.SaveChangesAsync();
/// </code>
/// </example>
public class TenantCategorySettings : BaseAuditableEntity<int>
{
    /// <summary>
    /// Gets or sets the tenant (jewelry store) identifier.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Foreign key to <see cref="Tenant"/> entity. Identifies which jewelry store
    /// this profit margin override applies to.
    /// </para>
    ///
    /// <para>
    /// <b>Relationship:</b>
    /// <list type="bullet">
    ///   <item><description>FK: TenantCategorySettings.TenantId → Tenant.Id</description></item>
    ///   <item><description>Required: Cannot be null</description></item>
    ///   <item><description>Unique Constraint: (TenantId, CategoryId) - prevents duplicate overrides</description></item>
    ///   <item><description>Indexed: Part of composite index with CategoryId for fast lookups</description></item>
    ///   <item><description>Delete Behavior: Cascade - deleting tenant removes all their category settings</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Multi-Tenancy Note:</b>
    /// This field is NOT automatically filtered by ITenantService query filters because
    /// TenantCategorySettings is a configuration entity that needs to be explicitly queried.
    /// Always filter by TenantId in queries to ensure tenant isolation.
    /// </para>
    ///
    /// <b>Query Pattern:</b>
    /// <code>
    /// var tenantSettings = await context.TenantCategorySettings
    ///     .Where(tcs => tcs.TenantId == currentTenantId)
    ///     .ToListAsync();
    /// </code>
    /// </remarks>
    public int TenantId { get; set; }

    /// <summary>
    /// Gets or sets the category identifier.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Foreign key to <see cref="Category"/> entity. Identifies which product category
    /// (rings, necklaces, bracelets, etc.) this profit margin override applies to.
    /// </para>
    ///
    /// <para>
    /// <b>Relationship:</b>
    /// <list type="bullet">
    ///   <item><description>FK: TenantCategorySettings.CategoryId → Category.Id</description></item>
    ///   <item><description>Required: Cannot be null</description></item>
    ///   <item><description>Unique Constraint: (TenantId, CategoryId) - one override per tenant per category</description></item>
    ///   <item><description>Indexed: Part of composite index with TenantId for fast lookups</description></item>
    ///   <item><description>Delete Behavior: Cascade - deleting category removes all tenant overrides</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Validation:</b>
    /// <list type="bullet">
    ///   <item><description>Category must exist (validated via FK constraint)</description></item>
    ///   <item><description>Category cannot be soft-deleted when creating new override</description></item>
    ///   <item><description>Category must be active (validated in application layer)</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Query Pattern:</b>
    /// <code>
    /// var ringSettings = await context.TenantCategorySettings
    ///     .Where(tcs => tcs.TenantId == tenantId && tcs.CategoryId == ringCategoryId)
    ///     .Include(tcs => tcs.Category)
    ///     .FirstOrDefaultAsync();
    /// </code>
    /// </remarks>
    public int CategoryId { get; set; }

    /// <summary>
    /// Gets or sets the custom profit margin percentage for this tenant-category combination.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Overrides <see cref="Category.DefaultProfitMargin"/> for this specific tenant.
    /// Represents the markup percentage added to gold cost to calculate selling price.
    /// </para>
    ///
    /// <para>
    /// <b>Calculation Logic:</b>
    /// <code>
    /// BasePrice = PureWeight * CurrentGoldRate
    /// SellingPrice = BasePrice * (1 + ProfitMargin / 100)
    ///
    /// Example with 25% tenant override:
    /// Gold Cost: 10,000 TRY
    /// Selling Price: 10,000 * 1.25 = 12,500 TRY
    /// Profit: 2,500 TRY (25% of base cost)
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Constraints:</b>
    /// <list type="bullet">
    ///   <item><description>Required: Must have a value</description></item>
    ///   <item><description>Range: 0.00 to 100.00 (validated via FluentValidation in application layer)</description></item>
    ///   <item><description>Precision: decimal(5,2) - supports values like 24.75%</description></item>
    ///   <item><description>Minimum: Cannot be negative (pricing logic requires non-negative margins)</description></item>
    ///   <item><description>Maximum: 100% cap (prevents accidental typos like 200% instead of 20%)</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Business Rules:</b>
    /// <list type="bullet">
    ///   <item><description>Zero margin (0.00%) is valid - used for break-even promotional pricing</description></item>
    ///   <item><description>Typical range: 10-30% for jewelry retail</description></item>
    ///   <item><description>Margins below 10% may indicate loss-leader strategy or bulk sales</description></item>
    ///   <item><description>Margins above 30% may indicate luxury positioning or custom artisan work</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Resolution Priority:</b>
    /// This margin is used only if <see cref="Product.ProfitMargin"/> is null for a specific product.
    /// If both are null, falls back to <see cref="Category.DefaultProfitMargin"/>.
    /// Service <see cref="IProfitMarginService.GetEffectiveMarginAsync"/> handles this resolution.
    /// </para>
    ///
    /// <b>Audit Importance:</b>
    /// Changes to profit margins are automatically tracked via BaseAuditableEntity.
    /// This is critical for:
    /// - Pricing audits and regulatory compliance
    /// - Historical price analysis and margin trends
    /// - Financial forecasting and profitability reports
    /// - Investigating customer price inquiries ("Why did the price change?")
    /// </remarks>
    public decimal ProfitMargin { get; set; }

    // ============ NAVIGATION PROPERTIES ============

    /// <summary>
    /// Gets or sets the tenant (jewelry store) that owns this category settings override.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Navigation property for the many-to-one relationship between TenantCategorySettings and Tenant.
    /// </para>
    ///
    /// <para>
    /// <b>Relationship:</b>
    /// Each tenant can have multiple category overrides (one per category).
    /// Use this navigation to access tenant details when querying settings.
    /// </para>
    ///
    /// <b>Lazy Loading:</b>
    /// Not automatically loaded. Use explicit Include for performance:
    /// <code>
    /// var settings = await context.TenantCategorySettings
    ///     .Include(tcs => tcs.Tenant)
    ///     .Where(tcs => tcs.CategoryId == categoryId)
    ///     .ToListAsync();
    /// </code>
    ///
    /// <b>Required:</b>
    /// This navigation is always populated because TenantId is a required foreign key.
    /// </remarks>
    public Tenant Tenant { get; set; } = null!;

    /// <summary>
    /// Gets or sets the category that this profit margin override applies to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Navigation property for the many-to-one relationship between TenantCategorySettings and Category.
    /// </para>
    ///
    /// <para>
    /// <b>Relationship:</b>
    /// Each category can have multiple tenant overrides (one per tenant).
    /// Use this navigation to access category details like name and default margin.
    /// </para>
    ///
    /// <b>Lazy Loading:</b>
    /// Not automatically loaded. Use explicit Include for performance:
    /// <code>
    /// var settings = await context.TenantCategorySettings
    ///     .Include(tcs => tcs.Category)
    ///     .Where(tcs => tcs.TenantId == tenantId)
    ///     .ToListAsync();
    /// </code>
    ///
    /// <b>Display Usage:</b>
    /// <code>
    /// foreach (var setting in tenantSettings)
    /// {
    ///     Console.WriteLine($"{setting.Category.Name}: {setting.ProfitMargin}%");
    ///     // Output: "Yüzük: 25.00%"
    /// }
    /// </code>
    ///
    /// <b>Required:</b>
    /// This navigation is always populated because CategoryId is a required foreign key.
    /// </remarks>
    public Category Category { get; set; } = null!;
}
