using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// Resolves the rates <see cref="ValuationMath"/> needs from a tenant's configuration, and says what
/// happens when the tenant has not configured any.
/// </summary>
/// <remarks>
/// <b>The fallback is the hallmark itself.</b> A shop that has not set its rates must still be able
/// to take scrap over the counter, and pricing metal at exactly what it is means the shop makes no
/// margin but never accidentally buys at a loss. Inventing a default margin would be worse: the shop
/// would pay less than the jeweler agreed, with nothing on screen saying why.
/// </remarks>
public static class ValuationRates
{
    /// <summary>
    /// Fineness to price against for <paramref name="purity"/> on the given
    /// <paramref name="side"/>, falling back to the hallmark when <paramref name="rate"/> is
    /// <c>null</c>.
    /// </summary>
    public static decimal PayableFineness(Karat purity, TenantScrapRate? rate, ValuationSide side) =>
        (rate, side) switch
        {
            (null, _) => purity.GetFineness(),
            (_, ValuationSide.Buy) => rate.BuyFineness,
            _ => rate.SellFineness,
        };

    /// <summary>
    /// Fineness to price <paramref name="asset"/>'s scrap against.
    /// </summary>
    /// <remarks>
    /// <para>Scrap only. Bullion used to arrive here too and was special-cased back out again — a
    /// stamped bar is assayed, so it carries no milyem spread — but a bar no longer reaches this at
    /// all: it is priced off the market's own quote for a bar, in
    /// <c>ValuationService.ValueBullionAsync</c>. The branch that used to sit here would now be a
    /// second, unreachable statement of that rule, which is worse than none.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="asset"/> carries no purity — it is cash or a coin, neither of which is priced
    /// by fineness.
    /// </exception>
    public static decimal PayableFinenessFor(ValuableRef asset, TenantScrapRate? rate, ValuationSide side)
    {
        if (asset.Purity is not { } purity)
            throw new InvalidOperationException($"{asset.AssetKey} is not priced by fineness.");

        return PayableFineness(purity, rate, side);
    }

    /// <summary>
    /// How far outside the market quote the shop trades this coin on the given
    /// <paramref name="side"/>, or zero when the tenant has set nothing.
    /// </summary>
    /// <remarks>
    /// Zero means the shop prices at exactly what the market quotes — a working default, not a broken
    /// one, and the same reasoning as the hallmark fallback above: never a margin the shop did not
    /// agree to, and never accidentally at a loss.
    /// </remarks>
    public static decimal MarginPercent(TenantCoinMargin? margin, ValuationSide side) =>
        (margin, side) switch
        {
            (null, _) => 0m,
            (_, ValuationSide.Buy) => margin.BuyMarginPercent,
            _ => margin.SellMarginPercent,
        };

    /// <summary>
    /// The scrap rates a tenant starts with: every gold karat present, both sides at the hallmark, no
    /// margin baked in and ready to edit.
    /// </summary>
    /// <remarks>
    /// <para><b>Gold karats only, because scrap is only gold.</b> A silver purity has no scrap to
    /// price — the one silver a drawer holds is a bar, priced off the market's quote — so a silver
    /// row here would be a setting that changes nothing.</para>
    ///
    /// <para>Every gold karat rather than the common ones: a shop that takes 8K in should not have to
    /// discover a missing row to find out it can.</para>
    /// </remarks>
    public static IEnumerable<TenantScrapRate> DefaultScrapRates() =>
        KaratFineness
            .GoldKarats.Order()
            .Select(purity => new TenantScrapRate
            {
                Purity = purity,
                BuyFineness = purity.GetFineness(),
                SellFineness = purity.GetFineness(),
            });
}
