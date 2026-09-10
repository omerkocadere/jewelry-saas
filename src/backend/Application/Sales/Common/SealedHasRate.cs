namespace KuyumSmart.Application.Sales.Common;

/// <summary>
/// One sealed rate over a period, with all the metal the fişler carrying it moved.
/// </summary>
/// <param name="Rate">
/// What a gram of has was rung up at. <c>null</c> when the feed was silent and nobody typed one —
/// and the legacy rows that stored a nought instead mean the same thing.
/// </param>
/// <param name="PureGoldGrams">
/// Fine grams that crossed the counter under it, both directions counted: on a takas the one rate
/// governed the metal going out and the metal coming in alike.
/// </param>
internal readonly record struct SealedRateGroup(decimal? Rate, decimal PureGoldGrams);

/// <summary>
/// What a gram of has was worth over a period, according to the shop's own fişler.
/// </summary>
/// <remarks>
/// <para><b>The Mal panel's two per-side rates are only readable against something.</b> Its help text
/// said "compare it to the market" while the screen showed no market rate, so the comparison was
/// homework nobody could do — and the one time it was done by hand it produced the wrong verdict
/// twice over.</para>
///
/// <para><b>Not today's quote.</b> Asked for "Bu ay" that would price August's trades in September,
/// and the gap it opened would read as a month of good or bad buying that never happened. Every fiş
/// already carries the rate it was sealed at, so the period can answer out of its own records and
/// stays honest for any range the screen offers.</para>
///
/// <para><b>Weighed by metal, never by fiş.</b> A twenty-gram trade and a half-gram one are one vote
/// each under a plain average, which lets the smallest transaction of the month move the shop's
/// stated rate as far as its largest.</para>
/// </remarks>
internal static class SealedHasRate
{
    /// <summary>The metal-weighted mean, or <c>null</c> when no priced metal moved.</summary>
    /// <remarks>
    /// Null rather than nought, and the distinction is the whole reason for the nullable return: a
    /// day of pure cash or a silver-only counter has no has rate, and "₺0,00" on that line reads as
    /// gold having been given away.
    /// </remarks>
    public static decimal? Average(IEnumerable<SealedRateGroup> groups)
    {
        decimal weighted = 0m;
        decimal weight = 0m;

        foreach (var group in groups)
        {
            // Both guards drop the group entirely rather than counting it at nought: an unpriced fiş
            // and a metal-less one each governed no priced gram, and either one folded in as a zero
            // quotes the shop a rate its counter never saw.
            if (group.Rate is not > 0m || group.PureGoldGrams <= 0m)
                continue;

            weighted += group.Rate.Value * group.PureGoldGrams;
            weight += group.PureGoldGrams;
        }

        return weight > 0m ? weighted / weight : null;
    }
}
