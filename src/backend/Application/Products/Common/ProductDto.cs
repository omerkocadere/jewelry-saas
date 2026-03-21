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
/// Price = (Workmanship + KaratFineness.GetFineness(Purity)) × NetWeight × GoldPrice × (1 + ProfitMargin/100)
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
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Determines how the selling price is calculated for this product.
    /// </summary>
    public PricingMode PricingMode { get; set; }

    /// <summary>
    /// The precious metal used in this product (Gold or Silver).
    /// Relevant only when <see cref="PricingMode"/> is <see cref="PricingMode.MetalRate"/>.
    /// </summary>
    public MetalType MetalType { get; set; }

    /// <summary>
    /// Gold karat purity. Null for FixedCost products.
    /// </summary>
    public Karat? Purity { get; set; }

    /// <summary>
    /// Physical scale weight in grams (tartı ağırlığı). Shown on labels. Informational only.
    /// Null for FixedCost products.
    /// </summary>
    public decimal? GrossWeight { get; set; }

    /// <summary>
    /// Net weight in grams used for all calculations (price, pure-gold grams).
    /// Null for FixedCost products.
    /// </summary>
    public decimal? NetWeight { get; set; }

    /// <summary>
    /// Workmanship (işçilik katsayısı) stored in the database.
    /// Computed Cost = Workmanship + KaratFineness.GetFineness(Purity).
    /// Null for FixedCost products.
    /// </summary>
    public decimal? Workmanship { get; set; }

    /// <summary>
    /// Fixed cost basis (maliyet fiyatı) in <see cref="FixedCostCurrency"/>.
    /// Null for MetalRate products, and null for public callers (confidential).
    /// </summary>
    public decimal? FixedCost { get; set; }

    /// <summary>
    /// Currency in which <see cref="FixedCost"/> is denominated.
    /// Null for MetalRate products, and null for public callers (confidential).
    /// </summary>
    public DisplayCurrency? FixedCostCurrency { get; set; }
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
    /// Null when the caller is not the product owner (stripped for non-owner/non-admin requests
    /// to avoid exposing sensitive pricing strategy to the public).
    /// </summary>
    public decimal? ProfitMargin { get; set; }

    /// <summary>
    /// Final calculated selling price.
    /// Calculated at runtime: (Workmanship + KaratFineness.GetFineness(Purity)) * NetWeight * GoldPrice * (1 + ProfitMargin/100).
    /// Set manually in CQRS query handlers after fetching current gold rates.
    /// </summary>
    /// <remarks>
    /// NOT stored in database - always calculated fresh to reflect current gold prices.
    /// </remarks>
    public decimal Price { get; set; }

    /// <summary>
    /// ISO 4217 currency code for the <see cref="Price"/> field (e.g. "TRY", "USD", "EUR").
    /// Derived from the tenant's <see cref="DisplayCurrency"/> preference at query time.
    /// </summary>
    public DisplayCurrency CurrencyCode { get; set; } = DisplayCurrency.TRY;

    /// <summary>
    /// Metal spot rate per gram in the tenant's display currency (same as <see cref="CurrencyCode"/>).
    /// For gold products: XAU_TRY gram rate. For silver products: XAG_TRY gram rate.
    /// Null when the rate service is unavailable or when PricingMode is FixedCost.
    /// </summary>
    public decimal? MetalRateDisplay { get; set; }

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
