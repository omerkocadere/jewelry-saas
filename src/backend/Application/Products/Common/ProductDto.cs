using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Data Transfer Object for Product entity.
/// Contains runtime-calculated fields like Price (based on current gold rates)
/// and direct S3 image URLs (via IS3ImageService).
/// </summary>
/// <remarks>
/// <para>
/// <b>Price Calculation:</b>
/// Price = Cost × WeightInGrams × GoldPrice × (1 + ProfitMargin/100)
/// where ProfitMargin is percentage (e.g., 15 for 15%)
/// </para>
///
/// <para>
/// <b>Image URL Construction:</b>
/// ImageUrls are direct S3 URLs via IS3ImageService.GetImageUrls():
/// Returns ProductImageUrls record with Small, Medium, Large, Original variants
/// </para>
/// </remarks>
public class ProductDto
{
    /// <summary>
    /// Product unique identifier.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Product code/SKU identifier (e.g., \"YZ001\", \"KL042\").
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gold karat value (8K, 10K, 14K, 18K, 22K, 24K).
    /// </summary>
    public Karat Purity { get; set; }

    /// <summary>
    /// Total weight of the jewelry piece in grams (including alloys and stones).
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Product cost as milyem (fineness) in decimal format (0.000-1.000).
    /// Example: 0.585 for 585 milyem (58.5% pure gold).
    /// Used for price calculation: Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100).
    /// </summary>
    public decimal Cost { get; set; }

    /// <summary>
    /// Category identifier (foreign key to Category entity).
    /// </summary>
    public int CategoryId { get; set; }

    /// <summary>Category short code (e.g., "YZK", "KLY"). Used as localization key.</summary>
    [JsonIgnore]
    public string CategoryCode { get; set; } = string.Empty;

    /// <summary>
    /// Category name for display (e.g., "Yüzük", "Kolye", "Bilezik").
    /// Localized per request culture via ILocalizer.
    /// </summary>
    public string CategoryName { get; set; } = string.Empty;

    /// <summary>
    /// Lifecycle state of the product: Draft, Active, or Archived.
    /// </summary>
    public ProductState State { get; set; }

    /// <summary>
    /// Indicates whether this product is accessible via public (anonymous) short code URLs.
    /// </summary>
    public bool IsPublic { get; set; }

    /// <summary>
    /// Profit margin percentage applied to the product.
    /// Example: 15.00 means 15% markup.
    /// </summary>
    public decimal ProfitMargin { get; set; }

    /// <summary>
    /// Final calculated selling price.
    /// Calculated at runtime: Cost * WeightInGrams * GoldPrice * ProfitMargin.
    /// Set manually in CQRS query handlers after fetching current gold rates.
    /// </summary>
    /// <remarks>
    /// NOT stored in database - always calculated fresh to reflect current gold prices.
    /// </remarks>
    public decimal Price { get; set; }

    /// <summary>
    /// Current gold exchange rate (TRY per gram) used for price calculation.
    /// Fetched from IExchangeRateService at query time.
    /// </summary>
    /// <remarks>
    /// Example: 2000.00 means 2000 TRY per gram of pure gold.
    /// </remarks>
    public decimal ExchangeRate { get; set; }

    /// <summary>
    /// Product description, notes, or special characteristics.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Direct S3 URL for the main product image (large size, longest-side max 800px, aspect ratio preserved).
    /// Used in product detail views and galleries.
    /// null if product has no images.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Retrieved from ProductImage with DisplayOrder == 1 (first/main image):
    /// <code>
    /// var mainImageKey = product.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault();
    /// MainImageUrl = mainImageKey != null ? s3ImageService.GetImageUrls(mainImageKey).Large : null;
    /// </code>
    /// </para>
    ///
    /// <b>Fallback:</b> If no images exist, null is returned (frontend shows placeholder).
    /// </remarks>
    public string? MainImageUrl { get; set; }
    public List<ProductImageDto> Images { get; set; } = [];

    /// <summary>
    /// Unique short code for public product access via QR codes and share links.
    /// Format: 6-character alphanumeric (e.g., \"AB12CD\").
    /// </summary>
    /// <remarks>
    /// Generated via Sqids from (TenantId, ProductId) tuple.
    /// Encoded at product creation, decoded at public access.
    ///
    /// <b>URL Structure:</b>
    /// https://kuyumsmart.com/p/AB12CD
    /// or
    /// https://{tenant.BaseUrl}/p/AB12CD
    /// </remarks>
    public string ShortCode { get; set; } = string.Empty;

    /// <summary>
    /// Tenant/organization name this product belongs to.
    /// Populated when the current query/endpoint includes tenant context.
    /// May be <c>null</c> if tenant information is not requested or not available.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Visibility:</b>
    /// <list type="bullet">
    ///   <item><description>SuperAdmin: Typically populated for multi-tenant oversight when querying across tenants.</description></item>
    ///   <item><description>Regular users: May be populated with their own tenant name, depending on the endpoint or query.</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Use Case:</b>
    /// SuperAdmin users can see which tenant owns each product when viewing cross-tenant product lists,
    /// enabling cross-tenant product management and analytics. Regular users may see their own tenant name
    /// for informational purposes.
    /// </para>
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TenantName { get; set; }

    /// <summary>
    /// Indicates whether the current user is the owner of this product.
    /// Used for conditional UI rendering (edit buttons, warnings) in the frontend.
    /// Populated only in GetProductByShortCodeQuery for public access scenarios.
    /// </summary>
    /// <remarks>
    /// <b>Security Rationale:</b>
    /// This boolean flag prevents leaking tenant information (TenantId/TenantName)
    /// to anonymous users while still enabling owner-specific UI features.
    /// Backend calculates this value; frontend reads it (single source of truth).
    /// </remarks>
    public bool IsOwner { get; set; }

    /// <summary>
    /// Warning messages for product owners/admins when product is not publicly accessible.
    /// Provides actionable feedback about why the product cannot be accessed publicly.
    /// Empty for anonymous users (security - no information disclosure).
    /// Populated for authenticated owners with specific business logic reasons.
    /// </summary>
    /// <example>
    /// ["Ürün Taslak durumunda ve halka açık erişime kapalı."]
    /// </example>
    public List<string> AccessWarnings { get; set; } = [];

    public int StoreId { get; set; }
    public string StoreName { get; set; } = string.Empty;
}
