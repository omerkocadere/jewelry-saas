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
/// Price = UnitPrice * ExchangeRate
/// (UnitPrice already includes profit margin from product creation)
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
    /// Gold purity/karat designation (e.g., \"14K\", \"18K\", \"22K\").
    /// </summary>
    public string? Purity { get; set; } = string.Empty;

    /// <summary>
    /// Total weight of the jewelry piece in grams (including alloys and stones).
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Pure gold weight in grams (WeightInGrams * purity percentage).
    /// Used for price calculation based on gold exchange rates.
    /// </summary>
    public decimal? PureWeight { get; set; }

    /// <summary>
    /// Category identifier (foreign key to Category entity).
    /// </summary>
    public int CategoryId { get; set; }

    /// <summary>
    /// Category name for display (e.g., \"Yüzük\", \"Kolye\", \"Bilezik\").
    /// Mapped from Product.Category.Name navigation property.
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
    /// Selling weight (Satışa Esas Ağırlık).
    /// Used for price calculation: Price = SellingWeight * ExchangeRate.
    /// </summary>
    public decimal SellingWeight { get; set; }

    /// <summary>
    /// Final calculated selling price.
    /// Calculated at runtime: SellingWeight * ExchangeRate.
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
    /// Direct S3 URL for the main product image (small size, 100x100px).
    /// Used in product listings, search results, and catalog thumbnails.
    /// null if product has no images.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Retrieved from ProductImage with IsMainImage = true:
    /// <code>
    /// var mainImageKey = product.Images.First(i => i.IsMainImage).ImageKey;
    /// MainImageUrl = s3ImageService.GetImageUrls(mainImageKey).Small;
    /// </code>
    /// </para>
    ///
    /// <b>Fallback:</b> If no images exist, null is returned (frontend shows placeholder).
    /// </remarks>
    public string? MainImageUrl { get; set; }

    /// <summary>
    /// Optional: Full image details with all size variants (Small, Medium, Large, Original).
    /// Only populated by GetByIdQuery for admin/edit pages where all sizes are needed.
    /// null for list queries (GetProductsQuery) to reduce payload size.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Usage:</b>
    /// <list type="bullet">
    ///   <item><description>Image galleries with zoom (Original)</description></item>
    ///   <item><description>Admin edit forms (all variants)</description></item>
    ///   <item><description>Download/print features (Original)</description></item>
    /// </list>
    /// </para>
    /// </remarks>
    public List<ProductImageDto>? Images { get; set; }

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
