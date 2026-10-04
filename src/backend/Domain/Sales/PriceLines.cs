using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// The two lines one line's price is measured against, in the document's own money.
/// </summary>
/// <remarks>
/// <para><b>Which figure is which is the whole rule</b>, and it was the part that went wrong: a çeyrek
/// out of the drawer arrived at <see cref="SalePolicy.ForSale"/> with the shop's standard selling
/// value in the <c>cost</c> slot and nothing in the <c>label</c> one. The standard is a price list,
/// not a cost — so a seller was refused a lira under it with no latitude to spend and no figure to
/// read, and an owner was asked to confirm a loss on a sale that carried the shop's full margin.</para>
///
/// <para><b>Money, never has.</b> The lines are compared against what the counter agreed, which is
/// money. Reconstructing them from the fine-gram columns meant multiplying a three-decimal figure back
/// by the rate, and the label that came out was a few lira above the one the POS had printed from the
/// same inputs — enough, at zero latitude, to refuse a sale rung up at exactly the price on the
/// screen.</para>
///
/// <para>Pure arithmetic, no database and no user — the same shape as <see cref="SalePolicy"/>, which
/// consumes it.</para>
/// </remarks>
/// <param name="Label">
/// The shop's own asking price for the line — what it would ordinarily have taken, or paid. <c>null</c>
/// when nothing priced it, which leaves the seller unbound rather than refused over a missing rate.
/// </param>
/// <param name="Red">
/// The point where the trade actually loses: what a piece cost the shop, or the fine metal inside a
/// valuable. <c>null</c> when the line has no such point.
/// </param>
public readonly record struct PriceLines(decimal? Label, decimal? Red)
{
    /// <summary>Nothing prices this line and nothing bounds it.</summary>
    public static PriceLines None => default;

    /// <summary>
    /// A barcoded piece: labelled at its cost plus the target margin, and losing below the cost.
    /// </summary>
    /// <param name="moneyCost">
    /// What the piece cost the shop, in the document's money and at full precision. <c>null</c> when
    /// the rate its pricing mode needs was unavailable.
    /// </param>
    /// <remarks>
    /// <para><b>The label is the figure on the screen, to the kuruş.</b> <c>cost × (1 + margin)</c>,
    /// rounded by <see cref="ValuationMath.RoundMoney"/> — the product screen's own formula, ending at the
    /// same multiplication and the same rounding. The till works a seller's floor out from the label it
    /// printed, so the server has to work it out from that figure too. Left unrounded, the two floors
    /// came a kuruş apart wherever there was latitude to spend: 12.467,114 less 10% is 11.220,40 here
    /// and, from the printed 12.467,11, 11.220,39 on the till — and a seller who typed exactly the floor
    /// on their screen was refused.</para>
    ///
    /// <para>The red line keeps its full precision. <see cref="SalePolicy.ForSale"/> rounds it once, where
    /// it is compared.</para>
    /// </remarks>
    public static PriceLines ForProduct(decimal? moneyCost, decimal profitMargin) =>
        new(moneyCost is { } cost ? ValuationMath.RoundMoney(cost * (1 + profitMargin / 100m)) : null, moneyCost);

    /// <summary>
    /// Something unbarcoded, on either side of the fiş: the shop's standard value is the label, and
    /// the metal inside it is the red line.
    /// </summary>
    /// <param name="metalValue">
    /// What the line's fine metal is worth at the document's rate. Honoured for scrap and bullion
    /// only — a coin is worth its quote and a banknote its face, and both trade above what they would
    /// melt for, so treating melt as a limit would refuse ordinary business on either side of the
    /// counter.
    /// </param>
    /// <remarks>
    /// One statement for both directions, because it is one rule: what the shop would have asked for
    /// a çeyrek and what it would have paid for hurda are the same kind of figure, and the metal is
    /// the same floor under one that it is a ceiling over the other.
    /// </remarks>
    public static PriceLines ForValuable(ValuableKind kind, decimal? standard, decimal? metalValue) =>
        new(standard, kind is ValuableKind.ScrapGold or ValuableKind.GoldBar ? metalValue : null);
}
