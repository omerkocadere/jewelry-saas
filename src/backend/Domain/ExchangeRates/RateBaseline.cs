namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// The reference price an incoming rate is judged against by the anomaly detector.
/// </summary>
/// <remarks>
/// <b>Median, not average, and the difference is not academic.</b> The baseline is built from the
/// rows immediately preceding the newest one, so a single corrupt tick lands in the baseline of the
/// ticks that follow it. Under an average, one row at twice the real price drags a ten-row baseline
/// up by about a tenth — more than <c>MaxDeviationPercentage</c> — so every <i>correct</i> rate
/// behind it reads as Anomalous until the bad row ages out. One bad tick took the counter off live
/// pricing for the next ten. A median ignores it outright.
/// <para>
/// The cost is a slower reaction to a genuine move: a real 6% jump needs a majority of the rows
/// before the median follows, where an average follows in two. Feed glitches — zeroes, a shifted
/// decimal, a symbol that stopped publishing — are the failure this pipeline actually sees, and a
/// jump that large inside half a minute is not one of them.
/// </para>
/// </remarks>
public static class RateBaseline
{
    /// <summary>
    /// Median of the usable prices, or <see langword="null"/> when there is nothing to compare
    /// against — no rows at all (a cold start, or a gap in the feed) or none with a real price.
    /// A <see langword="null"/> baseline skips the deviation check rather than failing it.
    /// </summary>
    /// <remarks>
    /// Non-positive prices are dropped here rather than at the call site: a zeroed row is a broken
    /// row, and letting one define what "normal" looks like is how a dead feed starts rejecting the
    /// live one. Callers get the rule whether or not they remembered it.
    /// </remarks>
    public static decimal? From(IEnumerable<decimal> prices)
    {
        var usable = prices.Where(static p => p > 0).ToArray();
        if (usable.Length == 0)
            return null;

        Array.Sort(usable);

        var mid = usable.Length / 2;

        // Even count has no single middle row; averaging the two straddling it keeps the baseline
        // from favouring whichever side of the split happens to be older.
        return usable.Length % 2 == 1 ? usable[mid] : (usable[mid - 1] + usable[mid]) / 2m;
    }
}
