using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// One line of what the customer took away.
/// </summary>
/// <remarks>
/// <para>A line is either a barcoded <see cref="ProductId"/> or an unbarcoded valuable — never both,
/// never neither. The counter sells both from the same basket: a ring off the shelf and two çeyrek
/// out of the drawer are one sale to the customer, so they are one document here.</para>
///
/// <para><b>The product fields are a snapshot.</b> A fiş from March must still print the weight it
/// was sold at after the product row is edited or trashed, so code, name and weights are copied — the
/// same reason <c>TransferRequestItem</c> copies them.</para>
///
/// <para><b>The line total is derived, never sent.</b> What a jeweler negotiates is the unit price
/// ("çeyreği 10.800'den"), so that is what the operator may overwrite; the total follows from it. A
/// total typed independently would let a line print arithmetic that does not add up.</para>
/// </remarks>
public sealed class SaleDocumentItem : BaseEntity<int>
{
    public int SaleDocumentId { get; }

    /// <summary>Set for a barcoded item; <c>null</c> for a valuable sold out of the drawer.</summary>
    public int? ProductId { get; private set; }

    // ── The valuable, as columns. Null throughout for a product line. ─────────
    public ValuableKind? Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>
    /// The karat of this line's metal — the valuable's for a drawer line, the product's for a
    /// barcoded one. One column because it is one fact; which side filled it is <see cref="ProductId"/>.
    /// </summary>
    public Karat? Purity { get; private set; }

    /// <summary>The valuable sold, or <c>null</c> when this line is a product.</summary>
    public ValuableRef? Asset => Kind is { } kind ? ValuableRef.From(kind, Currency, Purity, GoldCoinId) : null;

    // ── Product snapshot. Null throughout for a valuable line. ────────────────
    public string? ProductCode { get; private set; }
    public string? ProductName { get; private set; }
    public decimal? GrossWeight { get; private set; }
    public decimal? NetWeight { get; private set; }

    /// <summary>Pieces for a coin, grams for metal, and always <c>1</c> for a barcoded product.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>What one unit was sold at. Negotiated — not re-derivable from any rate.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary><see cref="UnitPrice"/> × <see cref="Quantity"/>, in the document's currency.</summary>
    public decimal LineTotal { get; private set; }

    /// <summary>Fine gold leaving on this line, in grams at nominal fineness. Zero for cash.</summary>
    public decimal PureGoldGrams { get; private set; }

    // ── What the line earned, in fine gold. See LineCosting. ──────────────────
    /// <summary>
    /// What this line should have been worth to the shop, in grams of has — the piece's own cost for a
    /// barcoded product, the shop's standard selling value for anything out of the drawer.
    /// </summary>
    /// <remarks>
    /// <b>Null is not zero.</b> Null means nothing could establish a basis — no rate, or nothing quotes
    /// this valuable — and the line is then left out of every profit figure and counted in
    /// <c>SaleDocument.UncostedLineCount</c>. Zero would report the whole line total as profit.
    /// </remarks>
    public decimal? CostPureGoldGrams { get; private set; }

    /// <summary>
    /// What the piece was meant to fetch, in grams of has: cost plus the product's target margin,
    /// snapshotted here so a later edit to the product cannot restate a closed fiş.
    /// </summary>
    /// <remarks>
    /// Null on a drawer line — the market quote it was priced against already is the target, and
    /// <c>SaleProfitTotals.Of</c> folds <see cref="CostPureGoldGrams"/> in its place.
    /// </remarks>
    public decimal? TargetPureGoldGrams { get; private set; }

    /// <summary>What the line actually fetched, in grams of has: <see cref="LineTotal"/> at the fiş's rate.</summary>
    public decimal? RealizedPureGoldGrams { get; private set; }

    /// <summary>
    /// <see cref="RealizedPureGoldGrams"/> − <see cref="CostPureGoldGrams"/>. The line's own answer to
    /// "what did we make on this".
    /// </summary>
    /// <remarks>
    /// <b>Stored rather than subtracted on read</b>, for the same reason <c>SaleDocumentTender.ChargedAmount</c>
    /// is: the report sums it in SQL, and a subtraction written there would round in the database while
    /// every figure beside it rounded in C#.
    /// </remarks>
    public decimal? ProfitPureGoldGrams { get; private set; }

    public string? Description { get; private set; }

    private SaleDocumentItem() { }

    /// <summary>A barcoded product off the shelf.</summary>
    /// <param name="costing">
    /// The piece's own cost and target in has, plus the fiş's rate. <see cref="LineCosting.None"/> when
    /// no rate was available — the sale still completes, it simply reports no profit.
    /// </param>
    public static SaleDocumentItem ForProduct(
        Product product,
        decimal unitPrice,
        decimal pureGoldGrams,
        LineCosting costing
    )
    {
        // A Product row is one physical piece — there is no quantity to choose, and so no basis to
        // choose either: the price of the piece and the total of the line are the same figure.
        var pricing = LinePricing.ForOnePiece(unitPrice);

        var item = new SaleDocumentItem
        {
            ProductId = product.Id,
            ProductCode = product.Code,
            ProductName = product.ProductName,
            Purity = product.Purity,
            GrossWeight = product.GrossWeight,
            NetWeight = product.NetWeight,
            Quantity = pricing.Quantity,
            UnitPrice = pricing.UnitPrice,
            LineTotal = pricing.Amount,
            PureGoldGrams = pureGoldGrams,
        };

        item.Cost(costing);
        return item;
    }

    /// <summary>An unbarcoded valuable out of the drawer — coins, bullion, or cash given as change.</summary>
    /// <exception cref="ArgumentException"><paramref name="asset"/> does not describe a valuable.</exception>
    /// <param name="pricing">
    /// What the line came to and which half of it the counter agreed. Carrying the resolved triple
    /// rather than a quantity and a price is what lets "bu partiye 10.000" reach the fiş as 10.000.
    /// </param>
    public static SaleDocumentItem ForValuable(
        ValuableRef asset,
        LinePricing pricing,
        decimal pureGoldGrams,
        LineCosting costing,
        string? description = null
    )
    {
        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        var item = new SaleDocumentItem
        {
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = pricing.Quantity,
            UnitPrice = pricing.UnitPrice,
            LineTotal = pricing.Amount,
            PureGoldGrams = pureGoldGrams,
            Description = description,
        };

        item.Cost(costing);
        return item;
    }

    /// <summary>
    /// Works out what the line realised and earned, from its own total and the fiş's rate.
    /// </summary>
    /// <remarks>
    /// Private and called from both factories rather than exposed: the realised figure is
    /// <c>LineTotal ÷ rate</c> and <see cref="LineTotal"/> is set two statements earlier, so a caller
    /// that could supply it could supply one that disagrees with the line it sits on.
    /// </remarks>
    private void Cost(LineCosting costing)
    {
        CostPureGoldGrams = costing.Cost;
        TargetPureGoldGrams = costing.Target;
        RealizedPureGoldGrams = SaleProfitMath.InPureGold(LineTotal, costing.PureGoldRate);
        ProfitPureGoldGrams =
            RealizedPureGoldGrams is { } realized && costing.Cost is { } cost ? realized - cost : null;
    }

}
