namespace KuyumSmart.Domain.Sales;

/// <summary>
/// What one fixed-cost line earned, in the currency its cost is kept in.
/// </summary>
/// <remarks>
/// <para><b>The one kind of line that is not measured in has.</b> A watch bought for 100 € and sold
/// for 200 € made 100 €, and saying so in grams would attach a jeweler's metal position to a piece
/// that carries none — the figure would move with the gold rate for a trade neither side thought was
/// about gold. The system already refuses to give a fixed-cost product a metal type or a hallmark;
/// this is the profit side of that same decision.</para>
///
/// <para><b>The answer is in the cost's currency, not the document's.</b> The cost is the fact the
/// shop is sure of — it paid it, in that money, and snapshotted it on the line — while the document's
/// currency is whatever the customer happened to settle in. Converting the cost instead would restate
/// what the shop paid every time a cross-rate moved.</para>
///
/// <para>Pure arithmetic: the conversion factors arrive from the caller, exactly as
/// <c>ProductEnrichment.CostOf</c> reads them off its pricing context.</para>
/// </remarks>
public static class FixedCostProfit
{
    /// <summary>
    /// <paramref name="lineAmount"/> converted into <paramref name="costCurrency"/>, less
    /// <paramref name="cost"/>.
    /// </summary>
    /// <param name="lineAmount">What the line sold for, in <paramref name="documentCurrency"/>.</param>
    /// <param name="cost">What the piece cost the shop, in <paramref name="costCurrency"/>.</param>
    /// <param name="conversions">
    /// Factors into <paramref name="costCurrency"/>, keyed by the currency they convert <i>from</i>:
    /// <c>sourceAmount × factor = amount in the cost currency</c>. The same shape and the same
    /// semantics <c>IExchangeRateService.GetConversionRatesAsync</c> hands the product-pricing path.
    /// </param>
    /// <returns>
    /// The line's profit, at the minor unit. <c>null</c> when nothing quotes the cross-rate — a
    /// fixed-cost fiş rung up in lira during an outage reports no profit rather than a guessed one.
    /// </returns>
    /// <remarks>
    /// <b>Self-conversion is 1 by definition and is never looked up.</b> A watch costed and sold in
    /// euros must report its 100 € whether or not the feed had anything to say that minute; reading
    /// it out of the dictionary would make the commonest case depend on a rate nobody needs.
    /// </remarks>
    public static decimal? Of(
        decimal lineAmount,
        DisplayCurrency documentCurrency,
        decimal cost,
        DisplayCurrency costCurrency,
        IReadOnlyDictionary<DisplayCurrency, decimal?> conversions
    )
    {
        if (documentCurrency == costCurrency)
            return Round(lineAmount) - cost;

        return conversions.GetValueOrDefault(documentCurrency) is > 0m and { } factor
            ? Round(lineAmount * factor) - cost
            : null;
    }

    /// <summary>
    /// The minor unit, applied to the converted sale figure and nowhere else.
    /// </summary>
    /// <remarks>
    /// The conversion is the only step that invents decimals: the cost is already money the shop paid
    /// and stored at two places, so the difference of the two is at two places as well. Rounding the
    /// difference instead would let a line print a profit that is not its sale minus its cost.
    /// </remarks>
    private static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
