using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>
/// What kind of <b>thing</b> crossed the counter, for a period's goods breakdown.
/// </summary>
/// <remarks>
/// <para><b>Money is not one of these, and that is the whole point.</b> A fiş has two sides — what the
/// drawer gave and what it took — and each side can hold money, goods, or both. Reading the two sides
/// as "satış" and "tahsilat" put the ₺60.000 handed over for a hurda in the same total as a ring sold
/// for ₺42.000, and the day showed ₺102.000 of sales against ₺102.000 of takings on a day that sold
/// one ring. Lira and grams are separated first, then direction — never the other way round.</para>
///
/// <para><see cref="ValuableKind"/> is nearly this list and cannot be it: it carries
/// <see cref="ValuableKind.Cash"/>, which is exactly what a goods breakdown must exclude, and it has
/// no member for a barcoded piece off the shelf, which is most of what a jeweler sells.</para>
/// </remarks>
public enum GoodsKind
{
    /// <summary>A barcoded piece off the shelf. Only ever sold — a purchase reaches the drawer unbarcoded.</summary>
    Product = 1,

    /// <summary>Minted gold (sarrafiye) — çeyrek, yarım, tam, ata, beşibirlik.</summary>
    GoldCoin = 2,

    /// <summary>Scrap gold (hurda) over the counter, held by karat.</summary>
    ScrapGold = 3,

    /// <summary>Gold bullion by weight (gram altın / külçe).</summary>
    GoldBar = 4,

    /// <summary>Silver bullion by weight (gümüş külçe).</summary>
    SilverBar = 6,

    /// <summary>
    /// Unbarcoded gold jewellery by weight (etiketsiz mamul).
    /// </summary>
    /// <remarks>
    /// Classified, though no fiş carries it yet (<c>ValuableKindExtensions.IsOnTheCounter</c>): the
    /// money/goods line below is total on purpose, and jewellery is goods on whichever day a document
    /// first moves it.
    /// </remarks>
    GoldJewelry = 7,
}

/// <summary>Sorting a fiş's lines into money and goods.</summary>
/// <remarks>
/// In the Application layer rather than the Domain: a fiş does not care that a report wants its lines
/// in two piles, and <see cref="GoodsKind"/> is the report's own word for what it found.
/// </remarks>
public static class GoodsKindExtensions
{
    /// <summary>What this valuable is, as goods — or <c>null</c> when it is money.</summary>
    /// <remarks>
    /// <b>The one place the money/goods line is drawn, and total on purpose.</b> A default arm would
    /// mean a valuable added to the enum silently became money: a silver ingot would land in the cash
    /// total and the day's takings would be wrong by its price, with nothing failing to compile. The
    /// twin map next door, <c>TenderKindExtensions.ToValuableKind</c>, was written out for exactly
    /// this after a <c>_ =&gt; Cash</c> arm did precisely that.
    /// </remarks>
    public static GoodsKind? ToGoodsKind(this ValuableKind kind) =>
        kind switch
        {
            ValuableKind.Cash => null,
            ValuableKind.GoldCoin => GoodsKind.GoldCoin,
            ValuableKind.ScrapGold => GoodsKind.ScrapGold,
            ValuableKind.GoldBar => GoodsKind.GoldBar,
            ValuableKind.SilverBar => GoodsKind.SilverBar,
            ValuableKind.GoldJewelry => GoodsKind.GoldJewelry,
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "This valuable has not been classified as money or goods. Say which it is before a report can add it up."
            ),
        };

    /// <summary>What a tender is, as goods — or <c>null</c> when the customer paid with money.</summary>
    /// <remarks>
    /// Routed through <see cref="TenderKindExtensions.ToValuableKind"/> rather than switching on the
    /// instrument again: cash, card and havale are three ways of handing over the same substance, and
    /// a second switch would be free to disagree with the first about which.
    /// </remarks>
    public static GoodsKind? ToGoodsKind(this TenderKind kind) => kind.ToValuableKind().ToGoodsKind();

    /// <summary>What an item line is, as goods — or <c>null</c> when the drawer handed over money.</summary>
    /// <param name="kind">
    /// The line's valuable, or <c>null</c> for a barcoded product — which is how
    /// <c>SaleDocumentItem</c> tells the two apart: a line is one or the other, never both.
    /// </param>
    public static GoodsKind? ItemToGoodsKind(this ValuableKind? kind) =>
        kind is { } valuable ? valuable.ToGoodsKind() : GoodsKind.Product;
}
