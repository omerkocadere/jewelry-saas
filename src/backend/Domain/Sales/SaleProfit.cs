using KuyumSmart.Domain.ExchangeRates;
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

    /// <summary>A line off the drawer, measured against what the drawer paid for it.</summary>
    /// <param name="unitCarryingCost">
    /// What one unit is held at, in grams of fine gold — <c>VaultPositionMath.CarryingUnitCost</c>,
    /// asked of the drawer's own writer so the fiş and the movement cannot quote different figures.
    /// <c>null</c> when the drawer cannot account for the whole holding, which leaves the line
    /// uncosted rather than free.
    /// </param>
    /// <remarks>
    /// <para><b>What the shop's own board would have asked is not a cost.</b> It was the basis here
    /// once, and it made real gains disappear: scrap taken in at 890 milyem and sold at the board's
    /// 916 earns 0,026 a gram, and measuring the sale against the board reported nothing. Cash was
    /// worse — its board price is its face, so every payout earned exactly zero while the drawer's own
    /// position screen showed the gain the shop had actually made. That was the second kâr the jeweler
    /// kept finding. A board is a plan; a gain is what a sale fetched over what the metal cost.</para>
    ///
    /// <para><b>No <see cref="Target"/>.</b> The drawer bought this and nobody labelled it, so it
    /// planned nothing to fall short of. <see cref="SaleProfitTotals.DrawerProfit"/> is what keeps its
    /// gain out of the variance.</para>
    /// </remarks>
    public static LineCosting FromVault(decimal? pureGoldRate, decimal? unitCarryingCost, decimal quantity) =>
        new(pureGoldRate, SaleProfitMath.HeldAt(unitCarryingCost, quantity), Target: null);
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
/// <param name="RateSource">
/// Where <paramref name="PureGoldRate"/> came from — the feed, or a figure somebody at the counter
/// typed while it was silent. <c>null</c> whenever the rate is, which <see cref="Of"/> guarantees by
/// returning <see cref="None"/> before it folds anything.
///
/// <para><b>Beside the rate, not handed to <c>SaleDocument.Complete</c> as an argument of its own.</b>
/// It is a fact <i>about</i> the rate, and the two passed separately can go out of step: nothing would
/// catch a fiş stamped <c>Feed</c> over a figure a jeweler typed, and every profit column on it would
/// then read as if the market had agreed to them. A number torn from the context that qualifies it is
/// the error this whole module exists to stop making.</para>
/// </param>
/// <param name="DrawerProfit">
/// The part of <paramref name="ItemProfit"/> that came off the drawer rather than the shelf — a
/// payout of cash the rate moved under, a çeyrek sold above what it was held at.
///
/// <para><b>Carried so the variance can exclude it.</b> A drawer line was never labelled, so it
/// planned nothing to fall short of; <c>Target − Cost</c> already leaves it out, because the fold
/// reads a drawer line's cost in place of its absent target. Leaving it in the profit term alone
/// made the two sides cover different lines, and a fiş that discounted a ring by 0,067 while earning
/// 0,153 on a payout read as 0,086 ahead of a price list it had missed.</para>
/// </param>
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
    PureGoldRateSource? RateSource,
    decimal Cost,
    decimal Target,
    decimal Realized,
    decimal ItemProfit,
    decimal DrawerProfit,
    decimal TenderProfit,
    decimal FinenessSurplus,
    short UncostedLineCount
)
{
    /// <summary>Nothing could be costed — no rate at all.</summary>
    public static SaleProfitTotals None => default;

    /// <summary>Every source of profit on the document, added up.</summary>
    public decimal TotalProfit => ItemProfit + TenderProfit;

    /// <summary>
    /// What the fiş's <b>labelled</b> lines made against what their labels planned:
    /// <c>(ItemProfit − DrawerProfit) − (Target − Cost)</c>.
    /// </summary>
    /// <remarks>
    /// <b>Signed the way every other figure in the app is signed</b> — negative is worse, and the
    /// screens colour it by that one rule. Stated as a shortfall it read the other way round, so a
    /// discounted fiş showed a cheerful <c>+0,067</c> and every screen printing it needed its own
    /// comment explaining that positive meant bad. A number that has to be defended twice is the
    /// wrong number.
    /// </remarks>
    public decimal TargetVariance => SaleProfitMath.TargetVariance(Cost, Target, ItemProfit - DrawerProfit);

    /// <summary>Folds the lines. Null contributions are skipped, and counted.</summary>
    /// <param name="rateSource">
    /// Where <paramref name="pureGoldRate"/> came from. Trailing and optional because the fold itself
    /// is indifferent to it — a caller with a rate and no story about it, which is every test of this
    /// arithmetic, gets the same totals either way. It rides along so that whatever is stored cannot
    /// hold one without the other.
    /// </param>
    public static SaleProfitTotals Of(
        decimal? pureGoldRate,
        IReadOnlyCollection<SaleDocumentItem> items,
        IReadOnlyCollection<SaleDocumentTender> tenders,
        PureGoldRateSource? rateSource = null
    )
    {
        if (pureGoldRate is not > 0m)
            return None;

        var uncosted =
            items.Count(i => i.CostPureGoldGrams is null) + tenders.Count(t => t.ProfitPureGoldGrams is null);

        return new SaleProfitTotals(
            PureGoldRate: pureGoldRate,
            RateSource: rateSource,
            Cost: items.Sum(i => i.CostPureGoldGrams ?? 0m),
            Target: items.Sum(i => i.TargetPureGoldGrams ?? i.CostPureGoldGrams ?? 0m),
            Realized: items.Sum(i => i.RealizedPureGoldGrams ?? 0m),
            ItemProfit: items.Sum(i => i.ProfitPureGoldGrams ?? 0m),
            DrawerProfit: items.Where(i => i.ProductId is null).Sum(i => i.ProfitPureGoldGrams ?? 0m),
            TenderProfit: tenders.Sum(t => t.ProfitPureGoldGrams ?? 0m),
            FinenessSurplus: tenders.Sum(t => t.FinenessSurplusPureGold(pureGoldRate)),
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

    /// <summary>
    /// A per-unit fine-gold cost applied to a quantity — what a whole drawer line is held at.
    /// </summary>
    /// <remarks>
    /// <b>Not an overload of <see cref="InPureGold"/>, deliberately.</b> That one divides by a rate
    /// and this one multiplies by a quantity; two methods with one name and opposite arithmetic is a
    /// call site nobody can read. The rounding is the module's, decided once in
    /// <see cref="ValuationMath.RoundFineGrams"/> — and applied to the product, because a lira held
    /// at 0,0001398 has rounds to nothing on its own.
    /// </remarks>
    public static decimal? HeldAt(decimal? unitCost, decimal quantity) =>
        unitCost is { } unit ? ValuationMath.RoundFineGrams(unit * quantity) : null;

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
