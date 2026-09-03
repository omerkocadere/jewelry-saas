using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// The fine gold a line was measured against, so the line can work out what it actually earned.
/// </summary>
/// <param name="PureGoldRate">
/// The document's own has gram rate, in the document's currency. <c>null</c> when no rate was
/// available — a feed outage does not stop a sale, it stops the profit figures.
/// </param>
/// <param name="Cost">
/// What this line <b>should</b> have been worth to the shop, in grams of has. For a barcoded piece
/// that is the piece's own cost — <c>(İşçilik + Milyem) × NetGram</c>. For anything out of the drawer
/// it is the shop's own standard selling value, converted at <paramref name="PureGoldRate"/>.
/// <c>null</c> when neither is knowable, which is what <c>UncostedLineCount</c> counts.
/// </param>
/// <param name="Target">
/// What the piece was meant to fetch: <paramref name="Cost"/> plus the product's target margin.
/// <c>null</c> for a drawer line — the market quote already <i>is</i> the target, so a second figure
/// beside it would only ever repeat it. <see cref="SaleProfitTotals.Of"/> reads the cost in its place.
/// </param>
/// <remarks>
/// <b>The realised figure is not in here, deliberately.</b> It is <c>LineTotal ÷ rate</c>, and the line
/// is the one thing that already knows its own total; letting a caller pass it in is letting a caller
/// pass in a number that disagrees with the line it sits on.
/// </remarks>
public readonly record struct LineCosting(decimal? PureGoldRate, decimal? Cost, decimal? Target)
{
    /// <summary>Nothing is known about this line's basis — no rate, or nothing quotes it.</summary>
    public static LineCosting None => default;

    /// <summary>A line off the drawer, whose basis is the shop's own standard value in money.</summary>
    /// <remarks>
    /// No <see cref="Target"/>: the quote it was priced against is the target, and restating it as a
    /// second column would make every drawer line look like it had a margin plan behind it.
    /// </remarks>
    public static LineCosting FromStandard(decimal? pureGoldRate, decimal? standardAmount) =>
        new(pureGoldRate, SaleProfitMath.InPureGold(standardAmount, pureGoldRate), Target: null);
}

/// <summary>
/// What the shop's own rules said a tender was worth, so the line can work out the gain on taking it.
/// </summary>
/// <param name="StandardAmount">
/// The tender's value at the shop's own rates, <b>in money</b> — <c>2,60 g × 0,570 × 7.000 = 10.374 ₺</c>
/// for scrap, the quote plus margin for a coin, and face value for money in the document's own
/// currency. Money rather than has because this is the figure the seller reads on screen and negotiates
/// against; the has conversion is this file's job, not the counter's.
/// </param>
public readonly record struct TenderCosting(decimal? PureGoldRate, decimal? StandardAmount)
{
    public static TenderCosting None => default;
}

/// <summary>
/// A whole document's profit, folded from its lines.
/// </summary>
/// <param name="UncostedLineCount">
/// Lines whose basis could not be established and which therefore contribute to no profit figure here.
/// Carried on the document so a report can say "3 lines are not in this number" without joining to the
/// lines to find out — and so that silence is never mistaken for zero.
/// </param>
/// <remarks>
/// <para><b>Cost is stored rather than derived.</b> It is tempting to read it back as
/// <c>Realized − ItemProfit</c>, and that identity holds only while every line is costed: an uncosted
/// line lands in <paramref name="Realized"/> and in neither of the other two, and the subtraction then
/// quietly reports the shop's cost as higher than it was. <see cref="TotalProfit"/> has no such hole —
/// both its terms exclude the same lines — so that one stays derived.</para>
///
/// <para><b>Target covers the same lines as Cost, or the gap between them means nothing.</b> A drawer
/// line carries no target of its own — its quote already is one — so the fold reads its cost as its
/// target. Summed over labelled lines alone, the 60.000 ₺ a hurda alımı pays out sat in
/// <paramref name="Cost"/> and not in <paramref name="Target"/>, and <see cref="TargetVariance"/>
/// reported the day 8,4 has ahead of a price list nobody had beaten.</para>
/// </remarks>
public readonly record struct SaleProfitTotals(
    decimal? PureGoldRate,
    decimal Cost,
    decimal Target,
    decimal Realized,
    decimal ItemProfit,
    decimal TenderProfit,
    short UncostedLineCount
)
{
    /// <summary>Nothing could be costed — no rate at all.</summary>
    public static SaleProfitTotals None => default;

    /// <summary>Every source of profit on the document, added up.</summary>
    public decimal TotalProfit => ItemProfit + TenderProfit;

    /// <summary>
    /// What the fiş made against what its labels planned: <c>ItemProfit − (Target − Cost)</c>.
    /// </summary>
    /// <remarks>
    /// <b>Signed the way every other figure in the app is signed</b> — negative is worse, and the
    /// screens colour it by that one rule. Stated as a shortfall it read the other way round, so a
    /// discounted fiş showed a cheerful <c>+0,067</c> and every screen printing it needed its own
    /// comment explaining that positive meant bad. A number that has to be defended twice is the
    /// wrong number.
    /// </remarks>
    public decimal TargetVariance => SaleProfitMath.TargetVariance(Cost, Target, ItemProfit);

    /// <summary>Folds the lines. Null contributions are skipped, and counted.</summary>
    public static SaleProfitTotals Of(
        decimal? pureGoldRate,
        IReadOnlyCollection<SaleDocumentItem> items,
        IReadOnlyCollection<SaleDocumentTender> tenders
    )
    {
        if (pureGoldRate is not > 0m)
            return None;

        var uncosted =
            items.Count(i => i.CostPureGoldGrams is null) + tenders.Count(t => t.ProfitPureGoldGrams is null);

        return new SaleProfitTotals(
            PureGoldRate: pureGoldRate,
            Cost: items.Sum(i => i.CostPureGoldGrams ?? 0m),
            Target: items.Sum(i => i.TargetPureGoldGrams ?? i.CostPureGoldGrams ?? 0m),
            Realized: items.Sum(i => i.RealizedPureGoldGrams ?? 0m),
            ItemProfit: items.Sum(i => i.ProfitPureGoldGrams ?? 0m),
            TenderProfit: tenders.Sum(t => t.ProfitPureGoldGrams ?? 0m),
            // A fiş with more lines than a short can hold is not a fiş. Saturating rather than
            // wrapping: a count that rolled over to a small number would read as "almost everything is
            // costed", which is the opposite of what it would mean.
            UncostedLineCount: (short)Math.Min(uncosted, short.MaxValue)
        );
    }
}

/// <summary>The one conversion every profit figure in the module goes through.</summary>
/// <remarks>
/// <b>Three decimals, and one place that decides so.</b> Every fine-gram figure in the app is rounded
/// to three; a division scattered across four entities would eventually round in four ways and the fiş
/// would stop adding up against its own report. That one place is
/// <see cref="ValuationMath.FineGramsOf"/> — this type adds the nullable lift the sale module needs
/// and nothing else.
/// </remarks>
public static class SaleProfitMath
{
    /// <summary>
    /// <paramref name="money"/> expressed in grams of fine gold at <paramref name="pureGoldRate"/>.
    /// </summary>
    /// <returns><c>null</c> when either side is unknown, or the rate is not usable.</returns>
    /// <remarks>
    /// The null arm is the whole reason this wrapper exists: a feed outage leaves a sale with no rate,
    /// and a profit figure that is <i>unknown</i> must not arrive as a zero that reads as "broke even".
    /// </remarks>
    public static decimal? InPureGold(decimal? money, decimal? pureGoldRate) =>
        money is { } amount && pureGoldRate is > 0m and { } rate ? ValuationMath.FineGramsOf(amount, rate) : null;

    /// <summary>What a label was set to earn: <c>Target − Cost</c>.</summary>
    public static decimal TargetProfit(decimal cost, decimal target) => target - cost;

    /// <summary>
    /// What was actually earned, against what the label planned: <c>profit − TargetProfit</c>.
    /// </summary>
    /// <remarks>
    /// <b>Negative is worse, and every screen colours it by that one rule.</b> The sign was inverted
    /// once, and a discounted fiş read as a cheerful <c>+0,067</c> until each screen printing it grew
    /// its own comment saying positive meant bad. One function decides it now — the document total,
    /// the profit report and a sold piece's outcome all subtract in the same direction, or the same
    /// figure disagrees with itself across three screens.
    /// </remarks>
    public static decimal TargetVariance(decimal cost, decimal target, decimal profit) =>
        profit - TargetProfit(cost, target);
}
