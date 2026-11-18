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
public sealed class SaleDocumentItem : BaseEntity<int>, ITenantEntity
{
    /// <summary>The tenant of the fiş it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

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

    /// <summary>
    /// What this line was worth in the fiş's own metal — the has that went out on it.
    /// </summary>
    /// <remarks>
    /// <para><b>Not the price, and that is the whole model.</b> A ring is its own <c>(işçilik +
    /// milyem) × net gram</c>, a çeyrek its has çarpanı, 2,60 gr of 14 ayar hurda the tenant's own has
    /// milyemi, a banknote its amount over the day's gram rate. What the counter agreed to sell it for
    /// decides what the customer owes and never enters here.</para>
    ///
    /// <para><b>Null is not zero.</b> Null means nothing could say — no gram rate for that money, a
    /// coin the catalog no longer carries — and one such leg leaves the whole document uncomputed
    /// (<c>SaleDocument.IsProfitUncomputed</c>). Zero would report the line as having been given away.
    /// Null also on a fixed-cost line, which carries no has at all and earns money instead.</para>
    /// </remarks>
    public decimal? FineValue { get; private set; }

    // ── A fixed-cost piece: a watch, an accessory. Null throughout otherwise. ─
    /// <summary>What the piece cost the tenant, in <see cref="CostCurrency"/>, snapshotted at sale time.</summary>
    /// <remarks>
    /// Copied off the product rather than joined back, for the reason the weights are: an edit to the
    /// card must not restate what a closed fiş earned.
    /// </remarks>
    public decimal? CostAmount { get; private set; }

    /// <summary>The money <see cref="CostAmount"/> and <see cref="Profit"/> are counted in.</summary>
    public DisplayCurrency? CostCurrency { get; private set; }

    /// <summary>
    /// What this line earned, in <see cref="CostCurrency"/>: the sale converted into the cost's own
    /// money, less the cost. <c>null</c> when nothing quoted the cross-rate.
    /// </summary>
    /// <remarks>
    /// A watch bought for 100 € and sold for 200 € made 100 €, whichever lira changed hands — see
    /// <see cref="FixedCostProfit"/> for why the answer is in the cost's currency and not the
    /// document's.
    /// </remarks>
    public decimal? Profit { get; private set; }

    public string? Description { get; private set; }

    private SaleDocumentItem() { }

    /// <summary>A barcoded piece off the shelf, measured in the fiş's own metal.</summary>
    /// <param name="fineValue">
    /// What the piece counts for in has — <c>FineSettlement.OfProduct</c>, which reads the piece's own
    /// milyem and işçilik and needs no rate at all. <c>null</c> when nothing can say.
    /// </param>
    public static SaleDocumentItem ForProduct(
        Product product,
        decimal unitPrice,
        decimal pureGoldGrams,
        decimal? fineValue
    )
    {
        var item = NewProduct(product, unitPrice, pureGoldGrams);
        item.FineValue = fineValue;
        return item;
    }

    /// <summary>
    /// A piece priced at a fixed cost — a watch, an accessory — which earns money rather than metal.
    /// </summary>
    /// <param name="conversions">
    /// Factors <b>into the piece's own cost currency</b>, keyed by the currency they convert from, as
    /// <c>IExchangeRateService.GetConversionRatesAsync</c> returns them. Never read when the document
    /// is written in that same currency, which is the ordinary case.
    /// </param>
    /// <remarks>
    /// <b>The profit is worked out in here rather than handed in</b>, for the reason the line total is
    /// derived rather than sent: it is a function of <see cref="LineTotal"/>, which this method sets
    /// two statements earlier, and a caller free to supply it is a caller free to supply one that
    /// disagrees with the line it sits on.
    /// </remarks>
    public static SaleDocumentItem ForFixedCostProduct(
        Product product,
        decimal unitPrice,
        DisplayCurrency documentCurrency,
        IReadOnlyDictionary<DisplayCurrency, decimal?> conversions
    )
    {
        var item = NewProduct(product, unitPrice, pureGoldGrams: 0m);

        // A card with no cost on it leaves the line — and so the fiş — uncomputed rather than
        // reporting the whole sale as earnings.
        if (product.FixedCostInfo is not { } cost)
            return item;

        item.CostAmount = cost.Cost;
        item.CostCurrency = cost.Currency;
        item.Profit = FixedCostProfit.Of(item.LineTotal, documentCurrency, cost.Cost, cost.Currency, conversions);

        return item;
    }

    /// <summary>An unbarcoded valuable out of the drawer — coins, bullion, or cash given as change.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="asset"/> does not describe a valuable, or describes one the counter does not hand out:
    /// unbarcoded jewellery (<see cref="ValuableKindExtensions.IsOnTheCounter"/>), or gold at any karat but gram
    /// altın's (<see cref="KaratFineness.GramGoldKarat"/>).
    /// </exception>
    /// <remarks>
    /// <b>What may leave on a line is the line's own rule.</b> The request is refused for both long before this,
    /// against the field that broke it (<c>CompleteSaleDocumentCommandValidator</c>); these are the invariants
    /// behind that message, for a caller that never passed a validator. A throw and not a <c>Result</c>, as the
    /// reference check beside them is: reaching here with either is a programming error, not something a seller
    /// did.
    /// </remarks>
    /// <param name="pricing">
    /// What the line came to and which half of it the counter agreed. Carrying the resolved triple
    /// rather than a quantity and a price is what lets "bu partiye 10.000" reach the fiş as 10.000.
    /// </param>
    /// <param name="fineValue">What the valuable counts for in the fiş's own metal, or <c>null</c>.</param>
    public static SaleDocumentItem ForValuable(
        ValuableRef asset,
        LinePricing pricing,
        decimal pureGoldGrams,
        decimal? fineValue,
        string? description = null
    )
    {
        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        if (!asset.Kind.IsOnTheCounter())
        {
            throw new ArgumentException(
                $"'{asset.AssetKey}' is unbarcoded jewellery, which is not sold on a fiş.",
                nameof(asset)
            );
        }

        if (asset.Kind == ValuableKind.Gold && asset.Purity != KaratFineness.GramGoldKarat)
        {
            throw new ArgumentException(
                $"'{asset.AssetKey}' is not gram altın: gold is handed out at {KaratFineness.GramGoldKarat} only.",
                nameof(asset)
            );
        }

        return new SaleDocumentItem
        {
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = pricing.Quantity,
            UnitPrice = pricing.UnitPrice,
            LineTotal = pricing.Amount,
            PureGoldGrams = pureGoldGrams,
            FineValue = fineValue,
            Description = description,
        };
    }

    /// <summary>The snapshot both product factories take, so neither can copy a different set of columns.</summary>
    private static SaleDocumentItem NewProduct(Product product, decimal unitPrice, decimal pureGoldGrams)
    {
        // A Product row is one physical piece — there is no quantity to choose, and so no basis to
        // choose either: the price of the piece and the total of the line are the same figure.
        var pricing = LinePricing.ForOnePiece(unitPrice);

        return new SaleDocumentItem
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
    }
}
