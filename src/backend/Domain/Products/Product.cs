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
    public string Purity { get; set; } = string.Empty;

    /// <summary>
    /// Total weight in grams.
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Pure gold weight in grams (fine weight). HAS
    /// </summary>
    public decimal PureWeight { get; set; }

    /// <summary>
    /// Foreign key to Category entity.
    /// Replaces the old string-based Category field with proper relational reference.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Migration Note:</b>
    /// Old string-based Category values ("Ring", "Necklace") will be mapped to CategoryId during migration:
    /// <code>
    /// UPDATE Products SET CategoryId = (SELECT Id FROM Categories WHERE Name = Products.Category)
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Relationship:</b>
    /// <list type="bullet">
    ///   <item><description>FK: Product.CategoryId → Category.Id</description></item>
    ///   <item><description>Required: Every product must belong to a category</description></item>
    ///   <item><description>Indexed: For fast category-based filtering</description></item>
    ///   <item><description>Delete Behavior: Restrict (prevent category deletion if products exist)</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Profit Margin Resolution:</b>
    /// Category provides DefaultProfitMargin used when neither Product.ProfitMargin
    /// nor TenantCategorySettings.ProfitMargin is specified.
    /// </remarks>
    public int CategoryId { get; set; }

    /// <summary>
    /// Unit price (base price before exchange rate multiplication).
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Lifecycle state of the product: Draft, Active, or Archived.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Controls product visibility and availability:
    /// <list type="bullet">
    ///   <item><description><b>Draft:</b> Not visible publicly, staff-only access</description></item>
    ///   <item><description><b>Active:</b> Available for sale, visible if IsPublic is true</description></item>
    ///   <item><description><b>Archived:</b> No longer active, retained for historical records</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Default Value:</b> Draft (new products start in draft state)
    /// </para>
    ///
    /// <para>
    /// <b>Business Rules:</b>
    /// <list type="bullet">
    ///   <item><description>Only Active products can be public (IsPublic requires State == Active)</description></item>
    ///   <item><description>QR codes on Draft products show "Product not available" message</description></item>
    ///   <item><description>Archived products redirect to "No longer available" page</description></item>
    /// </list>
    /// </para>
    /// </remarks>
    public ProductState State { get; set; } = ProductState.Draft;

    /// <summary>
    /// Indicates whether this product is accessible via public (anonymous) short code URLs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Public Access Authorization Logic:</b>
    /// Product is publicly accessible if ALL conditions are met:
    /// <code>
    /// IsPublic == true
    /// AND State == ProductState.Active
    /// AND Tenant.AllowPublicProducts == true
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Use Cases:</b>
    /// <list type="bullet">
    ///   <item><description><b>IsPublic = true:</b> Products with QR codes on jewelry tags, social media sharing</description></item>
    ///   <item><description><b>IsPublic = false:</b> Private inventory, VIP-only items, special orders</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Security Consideration:</b>
    /// Even if IsPublic = true, tenant can disable ALL public access by setting
    /// Tenant.AllowPublicProducts = false (emergency switch for privacy breaches).
    /// </para>
    ///
    /// <para>
    /// <b>Rate Limiting:</b>
    /// Public short code endpoints are rate-limited to 100 requests/minute per IP
    /// to prevent abuse and scraping. Authenticated users bypass rate limits.
    /// </para>
    ///
    /// <b>Default Value:</b> true (new products default to public unless explicitly marked private)
    /// </remarks>
    public bool IsPublic { get; set; } = true;

    /// <summary>
    /// Custom profit margin percentage for this specific product.
    /// Overrides tenant and category default profit margins.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Profit Margin Resolution Hierarchy:</b>
    /// <list type="number">
    ///   <item><description><b>Product.ProfitMargin</b> (THIS FIELD) - Highest priority</description></item>
    ///   <item><description>TenantCategorySettings.ProfitMargin - Tenant-specific category override</description></item>
    ///   <item><description>Category.DefaultProfitMargin - Fallback default</description></item>
    /// </list>
    /// IProfitMarginService.GetEffectiveMarginAsync() implements this resolution logic.
    /// </para>
    ///
    /// <para>
    /// <b>Price Calculation Example:</b>
    /// <code>
    /// PureWeight: 10g
    /// Current Gold Rate: 2000 TRY/g
    /// Profit Margin: 25% (from this field)
    ///
    /// Base Cost: 10 * 2000 = 20,000 TRY
    /// Selling Price: 20,000 * 1.25 = 25,000 TRY
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>When to Use Product-Level Margin:</b>
    /// <list type="bullet">
    ///   <item><description>Special promotional pricing (lower margin)</description></item>
    ///   <item><description>Premium handcrafted items (higher margin)</description></item>
    ///   <item><description>Clearance sales or discontinued items</description></item>
    ///   <item><description>Custom orders with unique pricing</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Nullable Behavior:</b>
    /// null = Use tenant/category margin (most common)
    /// 0.00 = Break-even pricing (no markup)
    /// 15.50 = 15.5% markup on gold cost
    /// </para>
    ///
    /// <b>Constraints:</b>
    /// - Range: 0.00 to 100.00 (validated via FluentValidation)
    /// - Precision: decimal(5,2)
    /// - Optional: null means inherit from tenant/category
    /// </remarks>
    public decimal? ProfitMargin { get; set; }

    /// <summary>
    /// Unique short code for quick product lookup.
    /// </summary>
    public string ShortCode { get; set; } = string.Empty;

    /// <summary>
    /// Product description/notes.
    /// </summary>
    public string? Description { get; set; }

    // ============================================================
    // Tenant Relationship (denormalized for performance)
    // ============================================================

    /// <summary>
    /// The tenant this product belongs to (denormalized from Store.TenantId).
    /// </summary>
    public int TenantId { get; set; }

    /// <summary>
    /// Navigation property to the tenant.
    /// </summary>
    public virtual Tenant? Tenant { get; set; }

    // ============================================================
    // Store Relationship
    // ============================================================

    /// <summary>
    /// The store this product belongs to.
    /// </summary>
    public int StoreId { get; set; }

    /// <summary>
    /// Navigation property to the store.
    /// </summary>
    public virtual Store? Store { get; set; }

    // ============================================================
    // Category Relationship
    // ============================================================

    /// <summary>
    /// Navigation property to the product category.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Provides access to category details like Name, DefaultProfitMargin, and DisplayOrder.
    /// </para>
    ///
    /// <para>
    /// <b>Lazy Loading:</b>
    /// Not automatically loaded. Use explicit Include:
    /// <code>
    /// var product = await context.Products
    ///     .Include(p => p.Category)
    ///     .FirstOrDefaultAsync(p => p.Id == productId);
    /// </code>
    /// </para>
    ///
    /// <b>Required:</b>
    /// This navigation is always populated because CategoryId is required.
    /// </remarks>
    public virtual Category Category { get; set; } = null!;

    // ============================================================
    // Image Gallery (Multi-Image Support)
    // ============================================================

    /// <summary>
    /// Collection of product images stored in Amazon S3.
    /// Replaces the old single Image byte[] field with multi-image gallery support.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Migration Strategy:</b>
    /// Old Product.Image (varbinary) will be migrated to S3:
    /// <list type="number">
    ///   <item><description>Upload existing Image bytes to S3 with generated ImageKey</description></item>
    ///   <item><description>Create ProductImage record with IsMainImage = true</description></item>
    ///   <item><description>Drop Product.Image column after successful migration</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Gallery Features:</b>
    /// <list type="bullet">
    ///   <item><description>Multiple images per product (front, side, detail views)</description></item>
    ///   <item><description>Drag-and-drop reordering via DisplayOrder</description></item>
    ///   <item><description>Main image designation for catalog thumbnails</description></item>
    ///   <item><description>Three sizes per image: original, medium (200x200), small (50x50)</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Query Pattern:</b>
    /// Always order by DisplayOrder for consistent gallery display:
    /// <code>
    /// var product = await context.Products
    ///     .Include(p => p.Images.OrderBy(img => img.DisplayOrder))
    ///     .FirstOrDefaultAsync(p => p.Id == productId);
    ///
    /// var mainImageUrl = product.Images
    ///     .FirstOrDefault(img => img.IsMainImage)
    ///     ?.GetMediumUrl(cloudFrontDomain);
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Delete Behavior:</b>
    /// <list type="bullet">
    ///   <item><description>Soft delete product → Images remain in S3 for recovery</description></item>
    ///   <item><description>Hard delete product → S3 files deleted via batch job</description></item>
    ///   <item><description>Delete single image → Remove from DB and S3 immediately</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Validation:</b>
    /// - Active products should have at least one image (enforced in application layer)
    /// - Exactly one image must have IsMainImage = true (enforced via unique filtered index)
    /// - Maximum 10 images per product (validated in CreateProductCommand)
    /// </remarks>
    public virtual ICollection<ProductImage> Images { get; set; } = [];
}
