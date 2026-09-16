using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// What one fiş earned, in one unit.
/// </summary>
/// <remarks>
/// <para><b>A row rather than a column, because the unit is not knowable in advance.</b> A gold fiş
/// earns has altın, a silver one has gümüş, and a fixed-cost one earns money in whichever currencies
/// its pieces were bought in — "100 € · 50 ₺" is one document's answer. Columns would mean a column
/// per unit, almost all of them null, and a fourth currency would be a migration.</para>
///
/// <para><b>Units are never added to each other.</b> Two rows on one document are two answers, and a
/// screen prints them side by side; a reader who wants one number has to pick a unit first.</para>
/// </remarks>
public sealed class SaleProfitAmount
{
    /// <summary>The register this figure is a number of.</summary>
    public SettlementUnit Unit { get; private set; }

    /// <summary>Signed. Negative is a loss, which is an ordinary thing for a fiş to be.</summary>
    public decimal Amount { get; private set; }

    private SaleProfitAmount() { }

    public SaleProfitAmount(SettlementUnit unit, decimal amount)
    {
        Unit = unit;
        Amount = amount;
    }
}

/// <summary>
/// The whole model, in two folds: what came in less what went out, or what the lines earned.
/// </summary>
/// <remarks>
/// <para><b>One rule.</b> A fiş's profit is the has of everything that arrived minus the has of
/// everything that left — the ring, the hurda, the banknotes, the card's net deposit, what was left
/// on the customer's account. The agreed sale price takes no part: it decides what the customer owes,
/// not what the shop made. A fiş that sells a 1,714 has ring for ₺12.000 and one that sells it for
/// ₺9.000 earn exactly the same, because in both the shop received 1,768 has of stuff.</para>
///
/// <para><b>A leg nobody can value stops the whole figure.</b> Not a smaller profit — no profit. A
/// difference missing one of its terms is not an approximation of anything, and a partial figure
/// printed as a total is the one number a jeweler would act on and should not.</para>
/// </remarks>
public static class SaleProfitMath
{
    /// <summary>
    /// Σ <paramref name="incoming"/> − Σ <paramref name="outgoing"/>, or <c>null</c> when any leg on
    /// either side could not be valued.
    /// </summary>
    /// <param name="incoming">
    /// Has arriving: the tenders, and a receivable the fiş leaves behind. <b>Signed</b> — a payable
    /// arrives here negative, because which way a residual points is the ledger's own sign and
    /// re-deriving it from a magnitude and a side would be a second opinion about the same fact.
    /// </param>
    /// <param name="outgoing">Has leaving: the items — pieces off the shelf, valuables off the drawer, change.</param>
    /// <remarks>
    /// No rounding: every leg arrives already at the module's three decimals, so the difference is
    /// exact and a fourth rounding here could only move it.
    /// </remarks>
    public static decimal? Profit(IEnumerable<decimal?> incoming, IEnumerable<decimal?> outgoing) =>
        Total(incoming) is { } arrived && Total(outgoing) is { } left ? arrived - left : null;

    /// <summary>
    /// What a fixed-cost fiş earned, one row per currency its pieces were costed in.
    /// </summary>
    /// <param name="lines">
    /// Every item on the document. <b>Only the barcoded ones are folded</b>: a fixed-cost fiş may hand
    /// change back over the counter, and that cash is part of what settled the sale rather than a
    /// thing the shop earned on. The classifier has already guaranteed that every <i>product</i> line
    /// on such a document is a fixed-cost piece.
    /// </param>
    /// <returns>
    /// The rows, ordered by unit so one document always reports them the same way round; <c>null</c>
    /// when any priced line could not be costed — an outage on the cross-rate, or a piece whose card
    /// carries no cost at all.
    /// </returns>
    public static IReadOnlyList<SaleProfitAmount>? FixedCostProfits(IEnumerable<SaleDocumentItem> lines)
    {
        var byUnit = new Dictionary<SettlementUnit, decimal>();

        foreach (var line in lines.Where(line => line.ProductId is not null))
        {
            if (line is not { Profit: { } profit, CostCurrency: { } currency })
                return null;

            var unit = currency.ToSettlementUnit();
            byUnit[unit] = byUnit.GetValueOrDefault(unit) + profit;
        }

        return [.. byUnit.OrderBy(row => row.Key).Select(row => new SaleProfitAmount(row.Key, row.Value))];
    }

    /// <summary>The sum, or <c>null</c> the moment one leg cannot say what it was worth.</summary>
    private static decimal? Total(IEnumerable<decimal?> legs)
    {
        var total = 0m;

        foreach (var leg in legs)
        {
            if (leg is not { } fine)
                return null;

            total += fine;
        }

        return total;
    }
}

/// <summary>
/// What the counter sealed a fiş against: the day's gram rates, and what its residual came to.
/// </summary>
/// <param name="PureGoldRate">
/// Has altın per gram in the document's own currency, or <c>null</c> when nothing quoted it. Sealed on
/// every fiş, whatever it settles in — it is what dates the document, and the Kasa screen reads the
/// drawer in has altın regardless of what was sold.
/// </param>
/// <param name="PureGoldRateSource">
/// Feed, or a figure somebody at the counter typed while the feed was silent. Beside the rate rather
/// than a parameter of its own: the two passed separately can go out of step, and a fiş stamped
/// <c>Feed</c> over a typed number would report every figure on it as if the market had agreed.
/// <c>null</c> exactly where <paramref name="PureGoldRate"/> is.
/// </param>
/// <param name="PureSilverRate">
/// Has gümüş per gram, sealed only on a silver fiş — the one kind whose profit is measured by it. The
/// counter has no way to type a silver rate, so a silver fiş rung up during an outage carries none and
/// reports no profit rather than one somebody guessed.
/// </param>
/// <param name="CurrentAccountFineValue">
/// What the fiş left on the customer's account, in the document's own metal and <b>signed the way the
/// ledger signs</b>: positive is a receivable, which is has arriving. <c>null</c> on a fixed-cost fiş,
/// which measures nothing in has, and on a metal fiş whose residual nobody could value — which is a
/// leg missing, and therefore a document with no profit figure at all.
/// </param>
public readonly record struct SaleSeal(
    decimal? PureGoldRate,
    PureGoldRateSource? PureGoldRateSource,
    decimal? PureSilverRate,
    decimal? CurrentAccountFineValue
);
