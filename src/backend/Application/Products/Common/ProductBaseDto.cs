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
    /// <c>null</c> when nothing prices the piece right now: the rate its pricing mode needs is unavailable.
    /// </summary>
    /// <remarks>
    /// <b>No price is said as no price.</b> It used to travel as <c>0</c>, which is a price: the till had to know that
    /// a zero from this field meant "the feed is out" and decode it before it could refuse to add the piece at nothing,
    /// and a list that forgot printed ₺0,00 on a ring. A reader that does not handle <c>null</c> now fails to compile
    /// instead.
    /// </remarks>
    public decimal? Price { get; set; }

    /// <summary>
    /// ISO 4217 currency code for <see cref="Price"/> (TRY, USD, or EUR).
    /// Derived from the tenant's preferred display currency at query time.
    /// </summary>
    public DisplayCurrency CurrencyCode { get; set; } = DisplayCurrency.TRY;

    /// <summary>
    /// What the piece cost the shop and what its label is set to fetch, in the has of its own metal.
    /// </summary>
    /// <remarks>
    /// <para>Not persisted — computed at query time, like <see cref="Price"/>, and rate-free: the same
    /// <c>(İşçilik + Milyem) × NetGram</c> the piece's fiş counts it at, so the card never prints a has
    /// the fiş does not.</para>
    ///
    /// <para><b><c>null</c> for a fixed-cost piece.</b> A watch has no has: its cost is money, in its own
    /// currency (<see cref="FixedCost"/>), and so is its profit. It used to be divided by the gold rate
    /// into a has figure, and a silver piece's money cost the same way — gold the shop never owned, and
    /// the one conversion between registers the profit model rules out.</para>
    ///
    /// <para><b>Confidential:</b> derived from <c>Workmanship</c> and the margin, so it is nulled wherever
    /// they are. Publishing it would hand a stranger the cost those fields are redacted to protect.</para>
    /// </remarks>
    public ProductFineCostDto? FineCost { get; set; }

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
    // The sale stamp — populated only when State == Sold, by whichever door sold the piece.
    // Cleared back to null when the product reverts to Active via MarkAsAvailableCommand.
    // ============================================================

    /// <summary>Final sale price agreed at checkout. <c>null</c> until the product is sold.</summary>
    public decimal? SoldPrice { get; set; }

    /// <summary>
    /// The has this piece counted for when it left the shop, in the has of its own metal — sealed at
    /// that moment and never recomputed. <c>null</c> until it is sold, and for a sale nothing could
    /// value.
    /// </summary>
    /// <remarks>
    /// <para><b>Not <see cref="FineCost"/>.</b> That figure is read off the card as it stands today and
    /// is what the piece would cost if it were still on the shelf; this one is what its sale counted it
    /// at. On a piece sold months ago whose işçilik has since been edited the two differ, and only this
    /// one matches what the sales report and the fiş say.</para>
    ///
    /// <para><b>Confidential</b> — see <c>ProductConfidentiality</c>. It spends işçilik, which beside a
    /// purity and a weight <i>is</i> the cost, so it is withheld exactly where <see cref="FineCost"/>
    /// and <see cref="Workmanship"/> are. A seller who could read it on a sold card would have the cost
    /// of every piece they had ever rung up.</para>
    /// </remarks>
    public decimal? SoldFineValue { get; set; }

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
