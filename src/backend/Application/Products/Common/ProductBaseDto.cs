using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.UserNames;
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
public abstract class ProductBaseDto : ISellerUserName
{
    public int Id { get; set; }

    /// <summary>Store-assigned product code (e.g. "YZK-00001").</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Product name (ürün adı). A free-text label such as "Figaro Bileklik". Nullable.
    /// </summary>
    public string? ProductName { get; set; }

    /// <summary>
    /// Determines how the selling price is calculated.
    /// <see cref="PricingMode.GramBased"/> — price tracks live gold/silver spot rates;
    /// <see cref="PricingMode.FixedCost"/> — price derives from a fixed cost amount.
    /// </summary>
    public PricingMode PricingMode { get; set; }

    /// <summary>
    /// The precious metal this product is made from (Gold or Silver).
    /// Null when <see cref="PricingMode"/> is <see cref="PricingMode.FixedCost"/>.
    /// </summary>
    public MetalType? MetalType { get; set; }

    /// <summary>
    /// Karat purity of the metal (e.g. Karat14, Silver925).
    /// <c>null</c> for <see cref="PricingMode.FixedCost"/> products.
    /// </summary>
    public Karat? Purity { get; set; }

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
    /// <b>Confidential</b> — see <c>ProductConfidentiality</c>. This one is the reason the block
    /// exists: workmanship plus a purity and a weight <i>is</i> the cost, so nulling the cost and
    /// leaving this redacts nothing.
    /// </summary>
    public decimal? Workmanship { get; set; }

    /// <summary>
    /// Profit margin percentage (e.g. 15.00 for 15% markup).
    /// </summary>
    /// <remarks>
    /// <b>Confidential</b> — see <c>ProductConfidentiality</c>. Declared here, once, rather than on
    /// each leaf: it used to be nullable on <see cref="ProductDto"/> and non-nullable on
    /// <c>ProductSummaryDto</c>, whose docblock reasoned that "the list endpoint is only reachable by
    /// authenticated owners and admins, so the margin is never hidden in this context". Every tenant
    /// role reaches that endpoint, and a type that cannot express "withheld" cannot withhold.
    /// </remarks>
    public decimal? ProfitMargin { get; set; }

    /// <summary>
    /// Fixed cost basis (maliyet fiyatı) denominated in <see cref="FixedCostCurrency"/>.
    /// Used only for <see cref="PricingMode.FixedCost"/> products.
    /// <c>null</c> for <see cref="PricingMode.GramBased"/> products.
    /// <b>Confidential:</b> nulled for non-owner callers on the public short-code endpoint.
    /// </summary>
    public decimal? FixedCost { get; set; }

    /// <summary>
    /// Currency in which <see cref="FixedCost"/> is denominated (TRY, USD, or EUR).
    /// <c>null</c> for <see cref="PricingMode.GramBased"/> products.
    /// <b>Confidential:</b> nulled alongside <see cref="FixedCost"/> for non-owner callers.
    /// </summary>
    public DisplayCurrency? FixedCostCurrency { get; set; }

    /// <summary>
    /// Combines <see cref="FixedCost"/> and <see cref="FixedCostCurrency"/> into a single
    /// value object so <see cref="ProductEnrichment.CalculatePrice"/> receives them atomically.
    /// <c>null</c> when either backing field is null.
    /// Not serialized — Application-layer use only.
    /// </summary>
    [JsonIgnore]
    internal FixedCostInfo? FixedCostInfo =>
        FixedCost is { } cost && FixedCostCurrency.HasValue ? new(cost, FixedCostCurrency.Value) : null;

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
    /// What the piece cost the shop, in grams of fine gold (has) — <c>(İşçilik + Milyem) × NetGram</c>.
    /// </summary>
    /// <remarks>
    /// <para>Not persisted — computed at query time, like <see cref="Price"/>. A gram-based gold piece
    /// answers this without any rate at all; a silver or fixed-cost piece is converted through its money
    /// cost at the day's has rate, which is why it can be <c>null</c> when the feed is down.</para>
    ///
    /// <para><b>Confidential:</b> derived from <c>Workmanship</c> / <c>FixedCost</c>, so it is nulled
    /// wherever they are. Publishing it would hand a stranger the cost those fields are redacted to
    /// protect, one division apart.</para>
    /// </remarks>
    public decimal? CostPureGoldGrams { get; set; }

    /// <summary>
    /// What the piece is meant to fetch, in grams of fine gold: <see cref="CostPureGoldGrams"/> plus the
    /// target margin. The label figure a realised sale is later measured against.
    /// </summary>
    /// <remarks><b>Confidential</b>, for the same reason as <see cref="CostPureGoldGrams"/>.</remarks>
    public decimal? TargetPureGoldGrams { get; set; }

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

    /// <summary>
    /// Display name of the tenant that owns this product. Populated by Mapster from
    /// <c>Product.Tenant.Name</c>. Primarily intended for the SuperAdmin product list view —
    /// regular tenant users see only their own tenant's products.
    /// </summary>
    public string? TenantName { get; set; }

    // ============================================================
    // Sale metadata — populated only when State == Sold (via MarkAsSoldCommand).
    // Cleared back to null when the product reverts to Active via MarkAsAvailableCommand.
    // ============================================================

    /// <summary>Final sale price agreed at checkout. <c>null</c> until the product is sold.</summary>
    public decimal? SoldPrice { get; set; }

    /// <summary>Currency in which <see cref="SoldPrice"/> is denominated. <c>null</c> until the product is sold.</summary>
    public DisplayCurrency? SoldCurrencyCode { get; set; }

    /// <summary>UTC timestamp when the product was marked as sold.</summary>
    public DateTimeOffset? SoldAt { get; set; }

    /// <summary>FK to the seller's user account at the time of sale; null if the sale predates sale metadata.</summary>
    public int? SoldByUserId { get; set; }

    /// <summary>Snapshot of the seller's full name at the time of sale (preserved if user is later renamed/deleted).</summary>
    public string? SoldByUserFullName { get; set; }

    /// <summary>
    /// The seller's account has since been deleted. <see cref="SoldByUserFullName"/> still carries the
    /// name as snapshotted at sale time; this only tells the client to mark it. Resolved after the
    /// query from <see cref="SoldByUserId"/>, so it stays false on the anonymous scan path, which
    /// redacts both sale fields.
    /// </summary>
    public bool SoldByUserIsDeleted { get; set; }

    // ============================================================
    // Measurement — physical dimension specific to the product category.
    // MeasurementValue is null when Category.MeasurementType == None (e.g. Sets).
    // CategoryMeasurementType, CategoryMeasurementMin, CategoryMeasurementMax are flattened
    // from Category via Mapster (same convention as CategoryCode, CategoryName).
    // ============================================================

    /// <summary>
    /// Physical measurement for this specific product instance.
    /// Interpretation depends on <see cref="CategoryMeasurementType"/>:
    /// Size → ring size number; Length → necklace length cm; Width → bracelet circumference cm; Diameter → diameter mm.
    /// <c>null</c> when category has no measurement (<see cref="CategoryMeasurementType.None"/>).
    /// </summary>
    public decimal? MeasurementValue { get; set; }

    /// <summary>Measurement dimension type inherited from the category. Controls label and validation.</summary>
    public CategoryMeasurementType CategoryMeasurementType { get; set; }

    /// <summary>Minimum allowed measurement value for this category. <c>null</c> means no lower bound.</summary>
    public decimal? CategoryMeasurementMin { get; set; }

    /// <summary>Maximum allowed measurement value for this category. <c>null</c> means no upper bound.</summary>
    public decimal? CategoryMeasurementMax { get; set; }
}
