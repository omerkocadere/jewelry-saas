using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Data Transfer Object for Product entity.
/// Contains runtime-calculated fields like Price (based on current gold rates)
/// and CloudFront image URLs (constructed from S3 keys).
/// </summary>
/// <remarks>
/// <para>
/// <b>Price Calculation:</b>
/// Price = (PureWeight * ExchangeRate) * (1 + EffectiveProfitMargin / 100)
///
/// Where EffectiveProfitMargin resolves from:
/// Product.ProfitMargin → TenantCategorySettings.ProfitMargin → Category.DefaultProfitMargin
/// </para>
///
/// <para>
/// <b>Image URL Construction:</b>
/// ImageUrls are full CloudFront URLs built from ProductImage.ImageKey:
/// https://d1234567890.cloudfront.net/{tenantId}/products/{productId}/{imageId}_medium.jpg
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
    /// CloudFront URL for the main product image (medium size, 200x200px).
    /// Used in product listings, search results, and catalog thumbnails.
    /// null if product has no images.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Constructed from ProductImage with IsMainImage = true:
    /// <code>
    /// MainImageUrl = $"https://{cloudFrontDomain}/{mainImage.ImageKey}_medium.jpg"
    /// </code>
    /// </para>
    ///
    /// <b>Fallback:</b> If no images exist, null is returned (frontend shows placeholder).
    /// </remarks>
    public string? MainImageUrl { get; set; }

    /// <summary>
    /// Array of CloudFront URLs for all product images (medium size, 200x200px).
    /// Ordered by ProductImage.DisplayOrder for consistent gallery display.
    /// Empty array if product has no images.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Usage:</b>
    /// <list type="bullet">
    ///   <item><description>Product detail galleries (PrimeNG Galleria component)</description></item>
    ///   <item><description>Image carousels and slideshows</description></item>
    ///   <item><description>Admin panel image management</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Query Handler Logic:</b>
    /// <code>
    /// dto.ImageUrls = product.Images
    ///     .OrderBy(img => img.DisplayOrder)
    ///     .Select(img => $"https://{cloudFrontDomain}/{img.ImageKey}_medium.jpg")
    ///     .ToArray();
    /// </code>
    /// </para>
    ///
    /// <b>Size Selection:</b>
    /// Medium (200x200px) is used for general display. For full resolution, use:
    /// <code>
    /// img.ImageKey}_original.jpg
    /// </code>
    /// </remarks>
    public string[] ImageUrls { get; set; } = [];

    /// <summary>
    /// Unique short code for public product access via QR codes and share links.
    /// Format: 6-character alphanumeric (e.g., \"AB12CD\").
    /// </summary>
    /// <remarks>
    /// Generated via HashidsNet from (TenantId, ProductId) tuple.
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
