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
    /// Has grams one piece of <paramref name="coin"/> counts for — the tenant's own figure, or the
    /// catalog convention when it has set none.
    /// </summary>
    /// <remarks>
    /// The coin's counterpart to <see cref="PayableFineness"/>'s hallmark fallback, and the same
    /// reasoning: a shop that has configured nothing trades at exactly what the market says a çeyrek
    /// is, which earns it nothing and costs it nothing.
    /// </remarks>
    public static decimal CoinPureGoldGrams(GoldCoin coin, TenantCoinRate? rate) =>
        rate?.PureGoldGrams ?? coin.PureGoldGrams;

    /// <summary>
    /// Has grams one piece of <paramref name="coin"/> is priced against on the given
    /// <paramref name="side"/> — multiplied by the has altın gram rate, this is the piece's price.
    /// </summary>
    public static decimal CoinPayablePureGoldGrams(GoldCoin coin, TenantCoinRate? rate, ValuationSide side) =>
        (rate, side) switch
        {
            (null, _) => coin.PureGoldGrams,
            (_, ValuationSide.Buy) => rate.BuyPureGoldGrams,
            _ => rate.SellPureGoldGrams,
        };

    /// <summary>
    /// The scrap rates a tenant starts with: every gold karat present, all three figures at the
    /// hallmark, no margin baked in and ready to edit.
    /// </summary>
    /// <remarks>
    /// <para><b>Gold karats only, because scrap is only gold.</b> A silver purity has no scrap to
    /// price — the one silver a drawer holds is a bar, priced off the market's quote — so a silver
    /// row here would be a setting that changes nothing.</para>
    ///
    /// <para><b>The has milyem starts at the hallmark too</b>, which is what makes an unconfigured
    /// shop's purchase earn exactly nothing: paid, charged and counted all coincide, so the has
    /// difference a fiş reports is zero rather than a figure the jeweler never chose.</para>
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
                PureFineness = purity.GetFineness(),
            });
}
