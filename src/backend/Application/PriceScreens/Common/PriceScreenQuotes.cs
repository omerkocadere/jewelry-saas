using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>
/// A shop's prices for its screens: every catalog valuable, both sides, one unit — from the counter's
/// own engine.
/// </summary>
/// <remarks>
/// <para><b>The counter's door.</b> Each figure is <see cref="IValuationService.ValueAsync"/> — the same
/// call the POS tile and the completed fiş make — so a screen cannot quote a valuable one way while the
/// counter charges another.</para>
///
/// <para><b>Once per shop, not once per TV.</b> Every open screen asks every three seconds. The answer is
/// cached per shop and currency for as long as a tick, so a shop with ten TVs prices its board once per
/// tick, and the rate feed's own five-second cache underneath means the database is read less still.
/// Three seconds is short enough that a changed margin reaches the screen within a tick; nothing needs
/// invalidating.</para>
/// </remarks>
internal sealed class PriceScreenQuotes(
    IValuationService valuation,
    PriceBoardCatalog catalog,
    IExchangeRateService exchangeRates,
    ICacheService cache,
    ICurrentUser currentUser
)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(3);

    public async Task<ScreenQuotes> ForAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        var tenantId =
            currentUser.TenantId
            ?? throw new InvalidOperationException("A shop's prices are only ever read by one of its own screens.");

        return await cache.GetOrCreateAsync(
            CacheTags.ForTenant(tenantId, $"price-screen-quotes:{currency}"),
            token => new ValueTask<ScreenQuotes>(QuoteAsync(currency, token)),
            [CacheTags.All],
            Lifetime,
            cancellationToken
        );
    }

    private async Task<ScreenQuotes> QuoteAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        var rows = new List<QuotedValuable>();

        foreach (var (asset, coinCode) in await catalog.AllAsync(cancellationToken))
        {
            var buy = await valuation.ValueAsync(asset, 1m, ValuationSide.Buy, currency, cancellationToken);
            var sell = await valuation.ValueAsync(asset, 1m, ValuationSide.Sell, currency, cancellationToken);

            // A reference built from the catalog and the hallmark lists is valid by construction, so a
            // refusal here is a defect — thrown rather than drawn as a gap that would look like a quiet feed.
            if (buy.IsFailure || sell.IsFailure)
                throw new InvalidOperationException(
                    $"The catalog's own {asset.AssetKey} was refused: {(buy.IsFailure ? buy.Error : sell.Error).Code}"
                );

            rows.Add(
                new QuotedValuable(
                    asset.AssetKey,
                    asset.Kind,
                    asset.Purity,
                    asset.Currency,
                    asset.GoldCoinId,
                    coinCode,
                    buy.Value.UnitPrice,
                    sell.Value.UnitPrice
                )
            );
        }

        // When the figures were last true. A feed gone quiet leaves every row unquoted, and the screen
        // then says since when — so a quiet feed falls back to its newest reading, however old.
        var asOf =
            (await exchangeRates.GetMetalRatesAsync(currency, cancellationToken)).Gold?.AsOf
            ?? (await exchangeRates.GetLastKnownMetalGramRateAsync(SettlementUnit.PureGoldGram, currency, cancellationToken))?.AsOf;

        return new ScreenQuotes(rows, asOf);
    }
}
