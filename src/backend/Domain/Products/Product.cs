using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Product entity representing a jewelry item.
/// Implements ITenantEntity for direct tenant isolation (denormalized TenantId for performance).
/// </summary>
public class Product : FullAuditableEntity<int>, ITenantEntity
{
    /// <summary>
    /// Product code/SKU identifier.
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Determines how the selling price is calculated for this product.
    /// Defaults to <see cref="PricingMode.GramBased"/> for all existing products.
    /// </summary>
    public PricingMode PricingMode { get; set; } = PricingMode.GramBased;

    /// <summary>
    /// The precious metal used in this product.
    /// Determines which gram rate (gold or silver) is applied in the price formula.
    /// Null when <see cref="PricingMode"/> is <see cref="PricingMode.FixedCost"/>.
    /// </summary>
    public MetalType? MetalType { get; set; }

    /// <summary>
    /// Gold or silver purity (ayar) value.
    /// Gold: Karat8, Karat10, Karat14, Karat18, Karat22, Karat24.
    /// Silver: Silver800, Silver835, Silver925, Silver999.
    /// Must correspond to <see cref="MetalType"/>: gold karats for Gold, silver ayar values for Silver.
    /// <c>null</c> when <see cref="PricingMode"/> is <see cref="PricingMode.FixedCost"/>.
    /// </summary>
    public Karat? Purity { get; set; }

    /// <summary>
    /// Scale (tartı) weight in grams — the physical weight shown on the jeweler's scale.
    /// This is the informational weight: shown on labels, visible to customers.
    /// All price and purity calculations use <see cref="NetWeight"/> instead.
    /// Null when <see cref="PricingMode"/> is <see cref="PricingMode.FixedCost"/>.
    /// </summary>
    public decimal? GrossWeight { get; set; }

    /// <summary>
    /// Net weight in grams used for all calculations (price, pure-gold grams, reports).
    /// By default equals <see cref="GrossWeight"/>; can be overridden by the user when
    /// the net billable weight differs from the scale reading (e.g. stone-subtracted weight).
    /// Null when <see cref="PricingMode"/> is <see cref="PricingMode.FixedCost"/>.
    /// </summary>
    public decimal? NetWeight { get; set; }

    /// <summary>
    /// Workmanship (işçilik katsayısı) added on top of the fineness coefficient for price calculation.
    /// </summary>
    /// <remarks>
    /// <para><b>A milyem coefficient, not money and not a percentage.</b> 100 milyem of labour on a 585
    /// piece is <c>0.100</c>, and the piece prices at <c>0.100 + 0.585</c> per gram. Column is
    /// <c>decimal(8,3)</c> and the validator bounds it to <b>[0, 0.999]</b>.</para>
    ///
    /// <para>This used to read "Range: 0 to &lt;100. Example: 15.001", which no caller has ever been able
    /// to store — <c>ProductCommandValidatorBase</c> refuses anything above 0.999. Left uncorrected it
    /// invites a reader to enter işçilik in lira.</para>
    ///
    /// <para>Price = <c>(Workmanship + Purity.Fineness) × NetWeight × MetalRate × (1 + ProfitMargin%)</c>;
    /// strip the last factor and what remains is the cost — see <see cref="ProductCost"/>.
    /// Null when <see cref="PricingMode"/> is <see cref="PricingMode.FixedCost"/>.</para>
    /// </remarks>
    public decimal? Workmanship { get; set; }

    /// <summary>
    /// Fixed cost basis in <see cref="FixedCostCurrency"/> (maliyet fiyatı).
    /// Selling price = FixedCost × (1 + ProfitMargin%).
    /// Snapshotted from user input at creation time. Null when <see cref="PricingMode"/> is <see cref="PricingMode.GramBased"/>.
    /// </summary>
    public decimal? FixedCost { get; set; }

    /// <summary>
    /// Currency in which <see cref="FixedCost"/> is denominated.
    /// Selected by the user at creation or update time; defaults to the tenant's preferred currency when not provided.
    /// <c>null</c> when <see cref="PricingMode"/> is <see cref="PricingMode.GramBased"/>.
    /// </summary>
    public DisplayCurrency? FixedCostCurrency { get; set; }

    /// <summary>
    /// Gets or sets the fixed cost as a value object, guaranteeing that cost and currency
    /// are always present together. Setting this updates <see cref="FixedCost"/> and
    /// <see cref="FixedCostCurrency"/>; setting to <c>null</c> clears both. Ignored by EF Core
    /// — the underlying columns are the backing store.
    /// </summary>
    public FixedCostInfo? FixedCostInfo
    {
        get => FixedCost.HasValue && FixedCostCurrency.HasValue ? new(FixedCost.Value, FixedCostCurrency.Value) : null;
        set
        {
            FixedCost = value?.Cost;
            FixedCostCurrency = value?.Currency;
        }
    }

    /// <summary>
    /// Profit margin percentage applied to the product.
    /// Must be greater than 0.
    /// Example: 15.00 means 15% markup.
    /// GramBased: Price = (Workmanship + Purity.GetFineness()) * NetWeight * MetalRate * (1 + ProfitMargin/100)
    /// FixedCost: Price = FixedCost * (1 + ProfitMargin/100)
    /// </summary>
    public decimal ProfitMargin { get; set; }

    public ProductState State { get; set; } = ProductState.Draft;
    public DateTimeOffset? TrashedAt { get; set; }
    public bool IsPublic { get; set; } = true;

    /// <summary>
    /// Alphanumeric short code for public product access via QR codes and share links
    /// (e.g. "ab12c"). Encoded from the (TenantId, ProductId) pair via Sqids at creation time.
    /// <c>null</c> until the two-phase insert transaction completes and assigns the encoded value.
    /// <c>null</c> on a committed row indicates an edge case (interrupted transaction).
    /// </summary>
    public string? ShortCode { get; set; }

    /// <summary>
    /// Optional legacy/external barcode value assigned by the store owner.
    /// Unique per tenant for non-deleted products when not null
    /// (enforced by a filtered unique index on TenantId + CustomBarcode WHERE CustomBarcode IS NOT NULL AND IsDeleted = 0).
    /// Different tenants may share the same value.
    /// A barcode may be reused after the previous product is soft-deleted.
    /// </summary>
    public string? CustomBarcode { get; set; }

    /// <summary>
    /// Product name (ürün adı). A free-text label for the product, e.g. "Figaro Bileklik".
    /// Previously stored inline in <see cref="Description"/> — now a dedicated, searchable column.
    /// </summary>
    public string? ProductName { get; set; }

    public string? Description { get; set; }

    // ============================================================
    // The sale stamp — written by every door a piece leaves the shelf by (see MarkSold),
    // cleared when it comes back (see ClearSaleStamp).
    // All fields are null for products that have never been sold.
    // SoldByUserFullName is a denormalised snapshot of the seller's name at the time of
    // sale so the historical record survives later renames or user deletion.
    // ============================================================
    public decimal? SoldPrice { get; set; }
    public DisplayCurrency? SoldCurrencyCode { get; set; }
    public DateTimeOffset? SoldAt { get; set; }

    /// <summary>
    /// The has this piece counted for when it left the shop — <c>net gram × (milyem + işçilik)</c>,
    /// sealed at that moment and never recomputed.
    /// </summary>
    /// <remarks>
    /// <para><b>A seal, which is the whole reason it is a column.</b> The card stays editable after the
    /// sale and the sale does not: an işçilik raised in June must not restate what March earned. The
    /// shelf side of every report reads the card because the piece is still on the shelf; the sold side
    /// reads this because the sale is over.</para>
    ///
    /// <para><b>The register is <see cref="MetalType"/>, and there is no second column for it.</b> Has
    /// gümüş never converts into has altın, so a reader has to know which of the two this belongs in —
    /// and it reads that off the card, exactly as it already does for the twin figure a fiş seals on
    /// <c>SaleDocumentItem.FineValue</c>, whose register is likewise the piece's own metal. Sealing the
    /// register here and reading it live there would be two rules for one figure.</para>
    ///
    /// <para><b>What makes that live read equivalent to a sealed one is that the register cannot
    /// move</b> while the piece is sold: <see cref="MetalType"/> and <see cref="PricingMode"/> are
    /// refused to every writer that can reach a sold row (<c>SoldPieceValuationLock</c>). Without that
    /// rule this column is a figure with no register — an edit to a sold card's metal would print a gold
    /// sale as has gümüş, and a switch to <see cref="Products.PricingMode.FixedCost"/> would drop it out
    /// of both registers with nothing saying so.</para>
    ///
    /// <para><b><c>null</c> means nothing could value the piece, never that it was free:</b> a
    /// fixed-cost piece (a watch has no has and earns money instead), a gram-based card missing a
    /// field, or a sale made before this column existed. Those sales are counted as unvalued by the
    /// sales report rather than summed as noughts.</para>
    ///
    /// <para><b>Confidential.</b> It spends işçilik, which beside a purity and a weight <i>is</i> what
    /// the piece cost — so it is withheld wherever the cost is (<c>ProductConfidentiality</c>).</para>
    /// </remarks>
    public decimal? SoldFineValue { get; set; }

    /// <summary>
    /// Optional physical measurement for this product (e.g. ring size, necklace length in cm, diameter in cm).
    /// The meaning depends on <c>Category.MeasurementType</c>. Null when the category has no measurement.
    /// Precision stored as decimal(5,2): up to 999.99.
    /// </summary>
    public decimal? MeasurementValue { get; set; }
    public int? SoldByUserId { get; set; }
    public string? SoldByUserFullName { get; set; }

    public int TenantId { get; set; }
    public virtual Tenant? Tenant { get; set; }
    public int StoreId { get; set; }
    public virtual Store? Store { get; set; }
    public int CategoryId { get; set; }
    public virtual Category? Category { get; set; }
    public virtual ICollection<ProductImage> Images { get; set; } = [];

    /// <summary>
    /// Moves the piece off the shelf, stamps who sold it for how much and when, and seals the has it
    /// counted for.
    /// </summary>
    /// <remarks>
    /// <para>The stamp moves together or the row is a lie. Every sales report reads
    /// <c>WHERE SoldAt IS NOT NULL</c> and prints <see cref="SoldPrice"/> beside
    /// <see cref="SoldByUserFullName"/>, so a caller that sets the state and forgets the seller
    /// produces a revenue figure that is quietly wrong — and half-set is indistinguishable from
    /// correct at every point after the write.</para>
    ///
    /// <para><b>The has is sealed here rather than passed in, so no door can forget it and none can
    /// pass a different figure.</b> Four doors sell a piece — the till, the product screen's quick
    /// sale, the edit form's state dropdown and a card created already sold — and the has they seal is
    /// one expression over the piece's own card: <see cref="ProductCost"/>, which is the same call
    /// <c>FineValuation.OfProduct</c> makes to value that piece's leg on a fiş. Gold answers in has
    /// altın and silver in has gümüş, and exactly one of the two ever answers at all, so the
    /// <c>??</c> below picks the piece's own register rather than mixing them.</para>
    ///
    /// <para><see cref="SoldByUserFullName"/> is a snapshot, not a join: the historical record has to
    /// survive the seller being renamed or removed.</para>
    /// </remarks>
    public void MarkSold(
        decimal price,
        DisplayCurrency currency,
        DateTimeOffset soldAt,
        int? sellerId,
        string? sellerFullName
    )
    {
        State = ProductState.Sold;
        SoldPrice = price;
        SoldCurrencyCode = currency;
        SoldAt = soldAt;
        SoldByUserId = sellerId;
        SoldByUserFullName = sellerFullName;
        SoldFineValue = ProductCost.PureGoldOf(this) ?? ProductCost.PureSilverOf(this);
    }

    /// <summary>
    /// Corrects what an already-sold piece went out for, leaving the rest of the stamp alone.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately not a re-seal.</b> The seller typed the wrong price and is fixing it; when and
    /// by whom the piece was sold has not changed, and neither has the has it counted for — re-reading
    /// <see cref="SoldFineValue"/> off today's card is precisely the restatement the seal exists to
    /// prevent, and a price correction is the likeliest moment for somebody to have edited the card
    /// too.
    /// </remarks>
    public void CorrectSalePrice(decimal price, DisplayCurrency currency)
    {
        SoldPrice = price;
        SoldCurrencyCode = currency;
    }

    /// <summary>
    /// Puts the piece back on the shelf and clears the sale stamp.
    /// </summary>
    /// <remarks>
    /// The exact inverse of <see cref="MarkSold"/>. A piece back in stock still carrying a
    /// <see cref="SoldAt"/> is counted as revenue by every report that reads it, and stays associated
    /// with a transaction that no longer exists.
    /// </remarks>
    public void ReturnToStock()
    {
        State = ProductState.Active;
        ClearSaleStamp();
    }

    /// <summary>
    /// Wipes the sale stamp without touching <see cref="State"/>.
    /// </summary>
    /// <remarks>
    /// For a row whose state is being set by its caller — a product created as a draft, where the
    /// stamp has to start empty but <see cref="ProductState.Active"/> would be the wrong state to
    /// force. One list of columns, so a field added to the stamp cannot be cleared by one path and
    /// left behind by the other; that is how <see cref="SoldFineValue"/> would have outlived the sale
    /// it belongs to.
    /// </remarks>
    public void ClearSaleStamp()
    {
        SoldPrice = null;
        SoldCurrencyCode = null;
        SoldAt = null;
        SoldByUserId = null;
        SoldByUserFullName = null;
        SoldFineValue = null;
    }
}
