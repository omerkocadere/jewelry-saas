namespace KuyumSmart.Domain.Products;

/// <summary>
/// Represents a jewelry product category with default profit margin configuration.
/// Categories organize products into logical groups (rings, necklaces, bracelets, etc.)
/// and provide default profit margin percentages that can be overridden at tenant or product level.
/// </summary>
/// <remarks>
/// <para>
/// <b>Multi-Tenancy:</b>
/// Categories are shared across all tenants in the system (global data).
/// Each tenant can override the default profit margin via <see cref="TenantCategorySettings"/>.
/// Individual products can further override with their own <see cref="Product.ProfitMargin"/>.
/// </para>
///
/// <para>
/// <b>Profit Margin Resolution Hierarchy:</b>
/// 1. Product.ProfitMargin (highest priority)
/// 2. TenantCategorySettings.ProfitMargin (tenant-specific override)
/// 3. Category.DefaultProfitMargin (fallback default)
/// </para>
///
/// <para>
/// <b>Display Order:</b>
/// Categories are sorted by DisplayOrder for consistent UI presentation.
/// Lower values appear first in dropdowns and category lists.
/// </para>
///
/// <para>
/// <b>Typical Jewelry Categories:</b>
/// <list type="bullet">
///   <item><description>Yüzük (Ring) - DefaultProfitMargin: 22%</description></item>
///   <item><description>Kolye (Necklace) - DefaultProfitMargin: 20%</description></item>
///   <item><description>Bilezik (Bracelet) - DefaultProfitMargin: 18%</description></item>
///   <item><description>Küpe (Earring) - DefaultProfitMargin: 22%</description></item>
///   <item><description>Halhal (Anklet) - DefaultProfitMargin: 18%</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Audit Trail:</b>
/// Extends <see cref="BaseAuditableEntity{T}"/> providing Created/Modified timestamps and user tracking.
/// Changes to default profit margins are automatically logged for compliance and pricing audits.
/// </para>
/// </remarks>
/// <example>
/// Creating a new category with default profit margin:
/// <code>
/// var category = new Category
/// {
///     Name = "Yüzük",
///     Description = "Altın yüzük çeşitleri",
///     DefaultProfitMargin = 22.0m, // 22% markup on gold cost
///     DisplayOrder = 1
/// };
/// </code>
///
/// Querying products with resolved profit margins:
/// <code>
/// var products = await context.Products
///     .Include(p => p.Category)
///     .Where(p => p.CategoryId == categoryId)
///     .Select(p => new {
///         p.Name,
///         EffectiveMargin = p.ProfitMargin ??
///                           p.Tenant.CategorySettings
///                               .FirstOrDefault(cs => cs.CategoryId == p.CategoryId)?.ProfitMargin ??
///                           p.Category.DefaultProfitMargin
///     })
///     .ToListAsync();
/// </code>
/// </example>
public class Category : BaseEntity<int>
{
    /// <summary>
    /// Gets or sets the category code used for product SKU generation.
    /// </summary>
    /// <remarks>
    /// <b>Format:</b> 2-5 uppercase alphanumeric characters (e.g., "YZK", "KLY").
    /// Used as prefix in product codes: {CategoryCode}-{RandomNumber}
    /// </remarks>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the category name displayed in UI and reports.
    /// </summary>
    /// <remarks>
    /// <b>Constraints:</b>
    /// <list type="bullet">
    ///   <item><description>Required: Cannot be null or empty</description></item>
    ///   <item><description>Max Length: 200 characters</description></item>
    ///   <item><description>Unique: No duplicate category names allowed</description></item>
    ///   <item><description>Indexed: For fast category lookups and filtering</description></item>
    /// </list>
    ///
    /// <b>Localization Note:</b>
    /// Currently stores Turkish names. Future enhancement could add multi-language support
    /// via CategoryTranslation entity with Language code and translated Name.
    ///
    /// <b>Examples:</b>
    /// "Yüzük", "Kolye", "Bilezik", "Küpe", "Halhal", "Alyans", "Set"
    /// </remarks>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the detailed description of the category.
    /// </summary>
    /// <remarks>
    /// Optional field providing additional context about the category.
    /// Used in admin panels for category management and documentation.
    /// Not typically displayed to end customers.
    ///
    /// <b>Constraints:</b>
    /// <list type="bullet">
    ///   <item><description>Max Length: 500 characters</description></item>
    ///   <item><description>Nullable: Description is optional</description></item>
    /// </list>
    ///
    /// <b>Examples:</b>
    /// "22K ve 14K altın yüzük çeşitleri. Taş eklemeli ve düz modeller.",
    /// "Her boydaki kolye çeşitleri. Zincir, plaka ve taşlı modeller dahil."
    /// </remarks>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the default profit margin percentage for products in this category.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Represents the markup percentage added to the base gold cost to calculate selling price.
    /// This is the fallback value used when neither the tenant nor the product specifies a custom margin.
    /// </para>
    ///
    /// <para>
    /// <b>Calculation Example:</b>
    /// If a 22K gold ring weighs 10 grams with 91.6% purity:
    /// <code>
    /// PureWeight = 10g * 0.916 = 9.16g
    /// GoldCost = 9.16g * CurrentGoldRate
    /// SellingPrice = GoldCost * (1 + DefaultProfitMargin / 100)
    ///
    /// Example with 22% margin and 2000 TRY/gram gold rate:
    /// GoldCost = 9.16 * 2000 = 18,320 TRY
    /// SellingPrice = 18,320 * 1.22 = 22,350.40 TRY
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Constraints:</b>
    /// <list type="bullet">
    ///   <item><description>Required: Must have a value</description></item>
    ///   <item><description>Range: 0.00 to 100.00 (validated via FluentValidation)</description></item>
    ///   <item><description>Precision: decimal(5,2) - supports values like 22.50%</description></item>
    ///   <item><description>Typical Range: 15-25% for jewelry categories</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Industry Standards (Turkey):</b>
    /// <list type="bullet">
    ///   <item><description>Rings: 20-22% (higher due to craftsmanship)</description></item>
    ///   <item><description>Necklaces: 18-20% (standard margin)</description></item>
    ///   <item><description>Bracelets: 16-18% (competitive pricing)</description></item>
    ///   <item><description>Earrings: 22-25% (smaller items, higher markup)</description></item>
    ///   <item><description>Wedding Bands: 15-18% (price-sensitive category)</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Override Hierarchy:</b>
    /// This default can be overridden at two levels:
    /// 1. Tenant Level: <see cref="TenantCategorySettings.ProfitMargin"/>
    /// 2. Product Level: <see cref="Product.ProfitMargin"/>
    ///
    /// Service <see cref="IProfitMarginService"/> resolves the effective margin following this hierarchy.
    /// </remarks>
    public decimal DefaultProfitMargin { get; set; }

    /// <summary>
    /// Gets or sets the sort order for displaying categories in UI.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Controls the display sequence in dropdowns, filters, and category lists.
    /// Lower values appear first. Typically assigned in increments of 10 to allow
    /// easy insertion of new categories without re-ordering existing ones.
    /// </para>
    ///
    /// <para>
    /// <b>Default Display Order:</b>
    /// <list type="number">
    ///   <item><description>1 - Yüzük (Ring) - Most common jewelry type</description></item>
    ///   <item><description>2 - Kolye (Necklace)</description></item>
    ///   <item><description>3 - Bilezik (Bracelet)</description></item>
    ///   <item><description>4 - Küpe (Earring)</description></item>
    ///   <item><description>5 - Halhal (Anklet)</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Database Query:</b>
    /// Categories are typically queried with:
    /// <code>
    /// var categories = await context.Categories
    ///     .OrderBy(c => c.DisplayOrder)
    ///     .ThenBy(c => c.Name)
    ///     .ToListAsync();
    /// </code>
    ///
    /// <b>Constraints:</b>
    /// - Default: 0
    /// - Range: 0 to int.MaxValue (no validation enforced)
    /// - Not unique: Multiple categories can share the same DisplayOrder (sorted by Name as tiebreaker)
    /// </remarks>
    public int DisplayOrder { get; set; }

    // ============ NAVIGATION PROPERTIES ============

    /// <summary>
    /// Gets or sets the collection of products belonging to this category.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Navigation property representing the one-to-many relationship between Category and Products.
    /// A category can contain multiple products (rings, necklaces, etc.).
    /// </para>
    ///
    /// <para>
    /// <b>Relationship Configuration:</b>
    /// <list type="bullet">
    ///   <item><description>FK: Product.CategoryId → Category.Id</description></item>
    ///   <item><description>Delete Behavior: Restrict (prevents category deletion if products exist)</description></item>
    ///   <item><description>Required: Product must have a category (non-nullable FK)</description></item>
    ///   <item><description>Indexed: CategoryId is indexed for fast filtering</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Lazy Loading:</b>
    /// Not automatically loaded. Use explicit Include for performance:
    /// <code>
    /// var category = await context.Categories
    ///     .Include(c => c.Products)
    ///     .FirstOrDefaultAsync(c => c.Id == categoryId);
    /// </code>
    /// </para>
    ///
    /// <b>Multi-Tenancy Note:</b>
    /// Products are tenant-isolated via global query filter on TenantId.
    /// This navigation includes only products visible to the current tenant context.
    /// To include all products across tenants (admin scenarios), use:
    /// <code>
    /// var allProducts = await context.Categories
    ///     .Include(c => c.Products.IgnoreQueryFilters())
    ///     .FirstOrDefaultAsync(c => c.Id == categoryId);
    /// </code>
    /// </remarks>
    public ICollection<Product> Products { get; set; } = new List<Product>();

    /// <summary>
    /// Gets or sets the collection of tenant-specific profit margin overrides for this category.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Navigation property representing the one-to-many relationship between Category and TenantCategorySettings.
    /// Allows each tenant to customize the profit margin for this category without affecting other tenants.
    /// </para>
    ///
    /// <para>
    /// <b>Use Case Example:</b>
    /// Global default: Yüzük category has 22% margin.
    /// Tenant A override: 25% margin (premium positioning).
    /// Tenant B override: 18% margin (competitive pricing).
    /// Tenant C: No override (uses 22% default).
    /// </para>
    ///
    /// <para>
    /// <b>Relationship Configuration:</b>
    /// <list type="bullet">
    ///   <item><description>FK: TenantCategorySettings.CategoryId → Category.Id</description></item>
    ///   <item><description>Unique Constraint: (TenantId, CategoryId) - one override per tenant per category</description></item>
    ///   <item><description>Delete Behavior: Cascade (removing category deletes tenant overrides)</description></item>
    ///   <item><description>Optional: Not all tenants need overrides</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Query Pattern:</b>
    /// <code>
    /// var effectiveMargin = await context.Categories
    ///     .Where(c => c.Id == categoryId)
    ///     .Select(c => c.TenantCategorySettings
    ///         .Where(tcs => tcs.TenantId == currentTenantId)
    ///         .Select(tcs => tcs.ProfitMargin)
    ///         .FirstOrDefault() ?? c.DefaultProfitMargin)
    ///     .FirstOrDefaultAsync();
    /// </code>
    ///
    /// <b>Service Layer:</b>
    /// Use <see cref="IProfitMarginService.GetEffectiveMarginAsync"/> instead of manual queries
    /// to properly handle the full resolution hierarchy (Product → Tenant → Category).
    /// </remarks>
    public ICollection<TenantCategorySettings> TenantCategorySettings { get; set; } = [];
}
