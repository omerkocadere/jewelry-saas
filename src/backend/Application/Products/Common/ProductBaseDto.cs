using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Abstract base DTO containing the fields shared between <see cref="ProductSummaryDto"/> and
/// <see cref="ProductDto"/>. Never returned directly from any endpoint.
/// <para>
/// Use <see cref="ProductSummaryDto"/> for paginated list responses and
/// <see cref="ProductDto"/> for single-product detail responses.
/// </para>
/// </summary>
public abstract class ProductBaseDto
{
    public int Id { get; set; }

    /// <summary>Store-assigned product code (e.g. "YZK-001").</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Determines how the selling price is calculated.
    /// <see cref="PricingMode.GramBased"/> — price tracks live gold/silver spot rates;
    /// <see cref="PricingMode.FixedCost"/> — price derives from a fixed cost amount.
    /// </summary>
    public PricingMode PricingMode { get; set; }

    /// <summary>
    /// The precious metal this product is made from (Gold or Silver).
    /// Relevant only when <see cref="PricingMode"/> is <see cref="PricingMode.GramBased"/>.
    /// </summary>
    public MetalType MetalType { get; set; }

    /// <summary>
    /// Karat purity of the metal (e.g. Karat14, Silver925).
    /// <see cref="Karat.None"/> for <see cref="PricingMode.FixedCost"/> products.
    /// </summary>
    public Karat Purity { get; set; } = Karat.None;

    /// <summary>
    /// Physical scale weight in grams (tartı ağırlığı). Printed on product labels.
    /// Informational only — calculations use <see cref="NetWeight"/>.
    /// <c>null</c> for <see cref="PricingMode.FixedCost"/> products.
    /// </summary>
    public decimal? GrossWeight { get; set; }

    /// <summary>
    /// Net weight in grams used for price and pure-metal gram calculations.
    /// <c>null</c> for <see cref="PricingMode.FixedCost"/> products.
    /// </summary>
    public decimal? NetWeight { get; set; }

    /// <summary>
    /// Workmanship coefficient (işçilik katsayısı) added to the karat fineness constant
    /// to form the total cost multiplier: <c>Cost = Workmanship + Purity.GetFineness()</c>.
    /// Used only for <see cref="PricingMode.GramBased"/> products.
    /// <c>null</c> for <see cref="PricingMode.FixedCost"/> products.
    /// <b>Confidential:</b> nulled for non-owner callers on the public short-code endpoint to
    /// prevent reverse-engineering of the store's cost structure.
    /// </summary>
    public decimal? Workmanship { get; set; }

    /// <summary>
    /// Fixed cost basis (maliyet fiyatı) denominated in <see cref="FixedCostCurrency"/>.
    /// Used only for <see cref="PricingMode.FixedCost"/> products.
    /// <c>null</c> for <see cref="PricingMode.GramBased"/> products.
    /// <b>Confidential:</b> nulled for non-owner callers on the public short-code endpoint.
    /// </summary>
    public decimal? FixedCost { get; set; }

    /// <summary>
    /// Currency in which <see cref="FixedCost"/> is denominated (TRY, USD, or EUR).
    /// <see cref="DisplayCurrency.None"/> for <see cref="PricingMode.GramBased"/> products.
    /// <b>Confidential:</b> set to <see cref="DisplayCurrency.None"/> alongside <see cref="FixedCost"/> for non-owner callers.
    /// </summary>
    public DisplayCurrency FixedCostCurrency { get; set; } = DisplayCurrency.None;

    /// <summary>
    /// Combines <see cref="FixedCost"/> and <see cref="FixedCostCurrency"/> into a single
    /// value object so <see cref="ProductEnrichment.CalculatePrice"/> receives them atomically.
    /// <c>null</c> when either backing field is null.
    /// Not serialized — Application-layer use only.
    /// </summary>
    [JsonIgnore]
    internal FixedCostInfo? FixedCostInfo =>
        FixedCost is { } cost && FixedCostCurrency != DisplayCurrency.None ? new(cost, FixedCostCurrency) : null;

    /// <summary>Database FK to the product category.</summary>
    public int CategoryId { get; set; }

    /// <summary>
    /// Category short code used as an i18n lookup key (e.g. "YZK" for Yüzük, "KLY" for Kolye).
    /// Populated by Mapster from <c>Product.Category.Code</c>.
    /// Not serialized — used exclusively in query handlers as the key for
    /// <c>ILocalizer["Category.{CategoryCode}.Name"]</c> before overwriting
    /// <see cref="CategoryName"/> with the localized value.
    /// </summary>
    [JsonIgnore]
    public string CategoryCode { get; set; } = string.Empty;

    /// <summary>
    /// Localized category display name (e.g. "Yüzük", "Kolye", "Bilezik").
    /// Set in query handlers via <c>ILocalizer</c> using <see cref="CategoryCode"/>.
    /// </summary>
    public string CategoryName { get; set; } = string.Empty;

    /// <summary>Lifecycle state of the product: Draft, Active, or Archived.</summary>
    public ProductState State { get; set; }

    /// <summary>
    /// Whether this product is accessible via its public short-code URL.
    /// Requires <see cref="ProductState.Active"/> state and the tenant's
    /// <c>AllowPublicProducts</c> flag to be true for anonymous access.
    /// </summary>
    public bool IsPublic { get; set; }

    /// <summary>
    /// Final calculated selling price in <see cref="CurrencyCode"/>.
    /// Not persisted — computed at query time by query handlers using
    /// current exchange rates via <see cref="ProductEnrichment.CalculatePrice"/>.
    /// Formula: <c>(Workmanship + Fineness) × NetWeight × MetalRate × (1 + ProfitMargin/100)</c>.
    /// </summary>
    public decimal Price { get; set; }

    /// <summary>
    /// ISO 4217 currency code for <see cref="Price"/> (TRY, USD, or EUR).
    /// Derived from the tenant's preferred display currency at query time.
    /// </summary>
    public DisplayCurrency CurrencyCode { get; set; } = DisplayCurrency.TRY;

    /// <summary>
    /// Alphanumeric short code for public product access via QR codes and share links
    /// (e.g. "ab12c"). Encoded from the (TenantId, ProductId) pair via Sqids at creation time.
    /// Length is at least <c>ShortCodeOptions.MinLength</c> characters (default: 5).
    /// <c>null</c> if the short code has not been assigned yet (interrupted transaction edge case).
    /// </summary>
    public string? ShortCode { get; set; }

    /// <summary>
    /// Optional legacy/external barcode value assigned by the store owner.
    /// <c>null</c> when no legacy barcode has been assigned.
    /// </summary>
    public string? CustomBarcode { get; set; }

    /// <summary>Database FK to the store this product belongs to.</summary>
    public int StoreId { get; set; }

    /// <summary>Display name of the store that owns this product.</summary>
    public string StoreName { get; set; } = string.Empty;
}
