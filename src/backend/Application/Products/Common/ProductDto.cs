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
    public string Purity { get; set; } = string.Empty;

    /// <summary>
    /// Total weight of the jewelry piece in grams (including alloys and stones).
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Pure gold weight in grams (WeightInGrams * purity percentage).
    /// Used for price calculation based on gold exchange rates.
    /// </summary>
    public decimal PureWeight { get; set; }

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
    /// Custom profit margin percentage for this product (if specified).
    /// null means inherit from tenant/category default.
    /// </summary>
    public decimal? ProfitMargin { get; set; }

    /// <summary>
    /// Unit price (base price before exchange rate multiplication).
    /// This field is typically UnitPrice from database, not the final calculated price.
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Final calculated selling price including profit margin.
    /// Calculated at runtime: (PureWeight * ExchangeRate) * (1 + EffectiveProfitMargin / 100)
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
    /// Array of direct S3 URLs for product images.
    /// Size depends on query context:
    /// - GetProductsQuery: Small (100x100px) for list thumbnails
    /// - GetByIdQuery/GetByShortCodeQuery: Large (800x800px) for detail view
    /// Empty array if product has no images.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Query Handler Logic:</b>
    /// <code>
    /// // For lists (GetProductsQuery)
    /// dto.ImageUrls = product.Images.Select(img => s3ImageService.GetImageUrls(img.ImageKey).Small).ToArray();
    ///
    /// // For detail pages (GetByIdQuery, GetByShortCodeQuery)
    /// dto.ImageUrls = product.Images.Select(img => s3ImageService.GetImageUrls(img.ImageKey).Large).ToArray();
    /// </code>
    /// </para>
    /// </remarks>
    public string[] ImageUrls { get; set; } = [];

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
    /// Internal: Main image S3 key (used for MainImageUrl generation).
    /// Not sent to client - only used during mapping.
    /// </summary>
    internal string? MainImageKey { get; set; }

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
    /// Tenant (jewelry store) name that owns this product.
    /// Mapped from Product.Tenant.Name navigation property.
    /// </summary>
    public string TenantName { get; set; } = string.Empty;
}
