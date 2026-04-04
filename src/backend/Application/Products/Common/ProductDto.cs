using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Full-detail product DTO returned by two endpoints:
/// <list type="bullet">
///   <item>
///     <c>GET /api/products/{id}</c> — authenticated owner or admin fetching a product for editing.
///   </item>
///   <item>
///     <c>GET /api/products/scan/{code}</c> — public or authenticated access via QR/barcode scan links.
///     Accepts both Sqids ShortCodes (cross-tenant, public) and CustomBarcodes (tenant-scoped, authenticated).
///   </item>
/// </list>
/// <para>
/// Extends <see cref="ProductBaseDto"/> with detail-only fields: full image gallery,
/// metal spot rate, free-text description, and owner-specific fields (<see cref="IsOwner"/>,
/// <see cref="AccessWarnings"/>).
/// </para>
/// <para>
/// <b>Confidential fields</b> (<see cref="ProfitMargin"/>, <see cref="ProductBaseDto.Workmanship"/>,
/// <see cref="ProductBaseDto.FixedCost"/>, <see cref="ProductBaseDto.FixedCostCurrency"/>)
/// are nulled for non-owner callers on the scan endpoint to prevent
/// exposure of the store's cost structure.
/// </para>
/// </summary>
public class ProductDto : ProductBaseDto
{
    /// <summary>
    /// Profit margin percentage (e.g. 15.00 for 15% markup).
    /// <c>null</c> when the caller is not the product owner (public short-code access by
    /// anonymous users or other tenants). Nullable to communicate this conditional visibility.
    /// </summary>
    public decimal? ProfitMargin { get; set; }

    /// <summary>Free-text product description, notes, or special characteristics.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Metal spot rate per gram in the tenant's display currency (<see cref="ProductBaseDto.CurrencyCode"/>).
    /// Gold products: XAU/g in display currency; silver products: XAG/g in display currency.
    /// <c>null</c> when the exchange-rate service is unavailable or when
    /// <see cref="ProductBaseDto.PricingMode"/> is <see cref="PricingMode.FixedCost"/>.
    /// </summary>
    public decimal? MetalRateDisplay { get; set; }

    /// <summary>
    /// Short label of the exchange-rate provider that supplied <see cref="MetalRateDisplay"/>.
    /// <c>"Harem"</c> or <c>"AK"</c> (Altınkaynak). <c>null</c> for FixedCost products or when
    /// the rate is unavailable.
    /// </summary>
    public string? MetalRateProvider { get; set; }

    /// <summary>
    /// Direct S3 URL for the main image at large size (≤800 px longest side, aspect ratio preserved).
    /// Corresponds to the image with the lowest <c>DisplayOrder</c>.
    /// <c>null</c> if the product has no images.
    /// </summary>
    public string? MainImageUrl { get; set; }

    /// <summary>
    /// Full image gallery ordered by <c>DisplayOrder</c>.
    /// Populated via Mapster projection from the product's <c>Images</c> collection, then
    /// enriched with pre-signed S3 URLs by <c>ProductEnrichment.EnrichDetailImages</c>.
    /// </summary>
    public List<ProductImageDto> Images { get; set; } = [];

    /// <summary>
    /// <c>true</c> when the authenticated caller's tenant matches the product's tenant.
    /// Populated only by the scan endpoint; used by the frontend to conditionally
    /// render owner-specific UI elements (edit button, access warnings).
    /// Always <c>false</c> for anonymous callers.
    /// </summary>
    public bool IsOwner { get; set; }

    /// <summary>
    /// Human-readable warnings shown to product owners when the product is not publicly accessible
    /// (e.g. still in Draft, not marked as public, or tenant has disabled public products).
    /// <b>Always empty for anonymous callers</b> — reasons are withheld to prevent information
    /// disclosure. Populated only by the scan endpoint for authenticated owners.
    /// </summary>
    public List<string> AccessWarnings { get; set; } = [];

    /// <summary>
    /// Tenant's preferred display currency; drives which exchange rate is fetched for price calculation.
    /// Projected via Mapster from <c>Product.Tenant.PreferredCurrency</c> (SQL JOIN, no extra round-trip).
    /// Not serialized — consumed solely by query handlers calling
    /// <c>IExchangeRateService.GetDisplayRatesAsync</c>.
    /// </summary>
    [JsonIgnore]
    public DisplayCurrency TenantPreferredCurrency { get; set; } = DisplayCurrency.TRY;

    /// <summary>
    /// Primary key of the tenant that owns this product.
    /// Projected via Mapster from <c>Product.TenantId</c> (no extra round-trip).
    /// Not serialized — compared against <c>ICurrentUser.TenantId</c> in the scan
    /// query handler to determine <see cref="IsOwner"/>.
    /// </summary>
    [JsonIgnore]
    public int TenantId { get; set; }

    /// <summary>
    /// Whether the owning tenant has enabled public product pages.
    /// Projected via Mapster from <c>Product.Tenant.AllowPublicProducts</c> (SQL JOIN, no extra round-trip).
    /// Not serialized — used by the scan query handler to guard anonymous access
    /// and to populate <see cref="AccessWarnings"/> for owners.
    /// </summary>
    [JsonIgnore]
    public bool TenantAllowPublicProducts { get; set; }
}
