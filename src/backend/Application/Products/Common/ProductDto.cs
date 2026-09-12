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
    /// Name of the feed that supplied <see cref="MetalRateDisplay"/>, as a
    /// <see cref="Domain.ExchangeRates.Provider"/> value. <c>null</c> for FixedCost products or when
    /// no feed had a usable rate. The client decides how to display it.
    /// </summary>
    public string? MetalRateProvider { get; set; }

    /// <summary>
    /// Full image gallery ordered by <c>DisplayOrder</c>.
    /// Populated via Mapster projection from the product's <c>Images</c> collection, then
    /// enriched with pre-signed S3 URLs by <c>ProductEnrichment.EnrichDetailImages</c>.
    /// </summary>
    public List<ProductImageDto> Images { get; set; } = [];

    /// <summary>
    /// What this piece earned and the fiş that recorded it.
    /// </summary>
    /// <remarks>
    /// <c>null</c> unless the piece is sold <b>and</b> the caller may see what the shop makes — the
    /// same boundary <see cref="ProfitMargin"/> sits behind, because a realised profit and a target
    /// margin give away the same thing. Filled by the detail and scan queries alike, through
    /// <c>ProductSaleLookup.FillSaleAsync</c>.
    /// </remarks>
    public ProductSaleOutcomeDto? SaleOutcome { get; set; }

    /// <summary>
    /// The fiş this piece went out on, or <c>null</c> when it was sold loose.
    /// </summary>
    /// <remarks>
    /// <para><b>Custody, and everyone in the shop may know it.</b> <see cref="SaleOutcome"/> is
    /// withheld from anyone who may not see what the shop makes; this is not, because a document
    /// number cannot be turned back into a cost. The distinction earns its keep at exactly one place:
    /// the seller who may press "Müsait Yap" is precisely the one who has to be told that this piece
    /// is not handed back that way — the fiş is. Folding this into <see cref="SaleOutcome"/> would
    /// hide that from the only role that needs it.</para>
    ///
    /// <para><b>Tenant, not rank.</b> A stranger scanning the piece is told nothing: the document
    /// belongs to somebody else's shop.</para>
    /// </remarks>
    public SaleDocumentRefDto? SoldOnDocument { get; set; }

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
    /// Projected via Mapster from <c>Product.Tenant.Settings.PreferredCurrency</c> (SQL JOIN, no extra round-trip).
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
    /// Projected via Mapster from <c>Product.Tenant.Settings.AllowPublicProducts</c> (SQL JOIN, no extra round-trip).
    /// Not serialized — used by the scan query handler to guard anonymous access
    /// and to populate <see cref="AccessWarnings"/> for owners.
    /// </summary>
    [JsonIgnore]
    public bool TenantAllowPublicProducts { get; set; }
}
