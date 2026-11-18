using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>
/// A tenant's prices for its boards — its TVs and the app's own: the has line and every catalog valuable,
/// both sides, one unit — from the counter's own engine.
/// </summary>
/// <remarks>
/// <para><b>The counter's door.</b> Each valuable's figure is <see cref="IValuationService.ValueAsync"/> —
/// the same call the POS tile and the completed fiş make — so a screen cannot quote a valuable one way
/// while the counter charges another. The has line comes from the same engine
/// (<see cref="IValuationService.QuotePureGoldAsync"/>), off the same rate and the same rate sheet.</para>
///
/// <para><b>Once per tenant per rate copy.</b> The key carries the copy's stamp and the tenant's margin
/// version, so every board of a tenant shares one count of each copy, and nothing needs invalidating: a new
/// copy, or a saved margin, is a new key.</para>
///
/// <para><b>The tenant is the data scope's</b> — the one whose margins the quotes are counted on, and the one a
/// saved margin advances the version of. A TV's board runs in the TV's tenant, a person's in theirs.</para>
/// </remarks>
internal sealed class PriceScreenQuotes(
    IValuationService valuation,
    PriceScreenCatalog catalog,
    IExchangeRateService exchangeRates,
    ICacheService cache,
    IDataScope dataScope,
    TenantRatesVersion versions
)
{
    /// <summary>
    /// Cleanup only: a board is replaced by a new key, not by its age. The key moves with every rate copy —
    /// every five seconds by default — so a longer life only keeps boards nobody can ask for any more; with a
    /// copy configured to live longer, an entry outlived by its key is just counted again, the same.
    /// </summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);

    public async Task<ScreenQuotes> ForAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        var tenantId =
            dataScope.Current.TenantId
            ?? throw new InvalidOperationException("A tenant's prices are only ever read inside the tenant.");

        // The board is a function of the rate copy and the tenant's margins, and its key says so: a new copy
        // or a saved margin is a new key, and the old board simply stops being asked for.
        var stamp = await exchangeRates.GetSnapshotStampAsync(cancellationToken);

        return await cache.GetOrCreateAsync(
            CacheTags.ForTenant(tenantId, $"price-screen-quotes:{currency}:{stamp}:{versions.For(tenantId)}"),
            token => new ValueTask<ScreenQuotes>(QuoteAsync(currency, token)),
            [CacheTags.All],
            Lifetime,
            cancellationToken
        );
    }

    private async Task<ScreenQuotes> QuoteAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        var rows = new List<PriceScreenRowDto>();

        foreach (var line in await catalog.AllAsync(cancellationToken))
        {
            var (buy, sell) = line.Valuable is { } asset
                ? (
                    await ValuableAsync(asset, ValuationSide.Buy, currency, cancellationToken),
                    await ValuableAsync(asset, ValuationSide.Sell, currency, cancellationToken)
                )
                : (
                    await valuation.QuotePureGoldAsync(ValuationSide.Buy, currency, cancellationToken),
                    await valuation.QuotePureGoldAsync(ValuationSide.Sell, currency, cancellationToken)
                );

            rows.Add(
                new PriceScreenRowDto(line.AssetKey, line.Kind, line.Purity, line.Currency, line.CoinCode, buy, sell)
            );
        }

        // When the figures were last true. A feed gone quiet leaves every row unquoted, and the screen
        // then says since when — so a quiet feed falls back to its newest reading, however old.
        var asOf =
            (await exchangeRates.GetMetalRatesAsync(currency, cancellationToken)).Gold?.AsOf
            ?? (
                await exchangeRates.GetLastKnownMetalGramRateAsync(
                    SettlementUnit.PureGoldGram,
                    currency,
                    cancellationToken
                )
            )?.AsOf;

        return new ScreenQuotes(rows, asOf);
    }

    private async Task<decimal?> ValuableAsync(
        ValuableRef asset,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var quote = await valuation.ValueAsync(asset, 1m, side, currency, cancellationToken);

        // A reference built from the catalog and the hallmark lists is valid by construction, so a refusal
        // here is a defect — thrown rather than drawn as a gap that would look like a quiet feed.
        return quote.IsSuccess
            ? quote.Value.UnitPrice
            : throw new InvalidOperationException(
                $"The catalog's own {asset.AssetKey} was refused: {quote.Error.Code}"
            );
    }
}
