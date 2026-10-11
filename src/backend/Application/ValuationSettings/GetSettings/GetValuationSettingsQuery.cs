using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.GetSettings;

/// <summary>
/// The shop's own board: what it buys, sells and counts gold, sarrafiye and silver bars at, what it quotes
/// has at, and what it says a gram of fine metal costs.
/// </summary>
/// <remarks>
/// <para>Not cacheable. It is read by one settings screen a few times a year, and a stale rate is a
/// shop pricing metal against a number it thinks it changed.</para>
///
/// <para><b>Active coins only.</b> A retired mintage still has movements pointing at it, but nobody is
/// setting a multiplier for a coin the shop no longer trades.</para>
///
/// <para><b>The saved rows come through <see cref="TenantRateSheet"/>, never off the context.</b> The
/// global tenant filter's null-tenant arm returns every shop's rows, which keyed by hallmark is a
/// duplicate-key throw — see that class for the rule in full. TenantAdmin-only endpoints keep a null
/// tenant out today; the sheet is what makes that a property of the read rather than of the route.</para>
///
/// <para><b>The feed's figures come back beside the shop's, and are never used to price anything
/// here.</b> A shop figure outranks the feed, so it is the one number on the board that can go stale
/// while looking fine. Printing what the market says next to it is how the screen lets a jeweler see
/// that at a glance — and <c>GetLastKnownMetalGramRateAsync</c> is the right door for it: it answers at
/// any age, where the pricing door refuses a stale row.</para>
///
/// <para><b>Note spreads only for a shop that keeps its books in lira</b>
/// (<see cref="ValuationRates.SpreadQuoteCurrency"/>). Every fiş is in the shop's own currency, and only a
/// lira fiş trades a note at the shop's spread; a dollar or euro shop converts at the plain rate. Offered
/// the rows anyway, it would save a spread the counter never charges. A shop that switches away from lira
/// keeps what it had saved — hidden, not deleted — and gets it back if it switches back.</para>
/// </remarks>
public sealed record GetValuationSettingsQuery : IQuery<ValuationSettingsDto>, ITenantScoped;

internal sealed class GetValuationSettingsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TenantRateSheet rateSheet,
    IExchangeRateService exchangeRates
) : IQueryHandler<GetValuationSettingsQuery, ValuationSettingsDto>
{
    public async Task<Result<ValuationSettingsDto>> Handle(
        GetValuationSettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var savedGold = await rateSheet.GoldAsync(cancellationToken);
        var savedCoins = await rateSheet.CoinsAsync(cancellationToken);
        var savedBars = await rateSheet.SilverBarsAsync(cancellationToken);
        var savedFine = await rateSheet.FineRatesAsync(cancellationToken);

        // Every hallmark, in the order ValuationRates lists them — the defaults are the fallback the
        // pricing path already applies, so the sheet shows exactly what the counter would charge.
        var goldRates = ValuationRates
            .DefaultGoldRates()
            .Select(fallback => Row(savedGold.GetValueOrDefault(fallback.Purity) ?? fallback))
            .ToList();

        // Whole entities rather than a projection: the fallback rule is stated once, in ValuationRates,
        // and it takes the coin. Fourteen rows on a screen a shop opens a few times a year.
        var coins = await context
            .GoldCoins.AsNoTracking()
            .Where(c => c.IsActive)
            // Code is the stable tiebreaker: DisplayOrder is not unique, and ordering by it alone
            // reshuffles equal-order rows between requests.
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Code)
            .ToListAsync(cancellationToken);

        var coinRates = coins
            .Select(coin =>
            {
                var rate = savedCoins.GetValueOrDefault(coin.Id);

                return new CoinRateDto(
                    coin.Id,
                    coin.Code,
                    ValuationRates.CoinPureGoldGrams(coin, rate),
                    ValuationRates.CoinPayablePureGoldGrams(coin, rate, ValuationSide.Buy),
                    ValuationRates.CoinPayablePureGoldGrams(coin, rate, ValuationSide.Sell),
                    coin.PureGoldGrams
                );
            })
            .ToList();

        var silverBarRates = ValuationRates
            .DefaultSilverBarRates()
            .Select(fallback => Row(savedBars.GetValueOrDefault(fallback.Purity) ?? fallback))
            .ToList();

        var fineRates = new List<ShopFineRateDto>();

        foreach (var metal in Enum.GetValues<FineMetal>())
        {
            foreach (var currency in Enum.GetValues<DisplayCurrency>())
            {
                var shop = savedFine.GetValueOrDefault((metal, currency));
                var feed = await exchangeRates.GetLastKnownMetalGramRateAsync(
                    metal.ToSettlementUnit(),
                    currency,
                    cancellationToken
                );

                fineRates.Add(
                    new ShopFineRateDto(
                        metal,
                        currency,
                        shop?.GramPrice,
                        shop is null ? null : shop.LastModified ?? shop.Created,
                        feed?.Price,
                        feed?.AsOf,
                        feed?.Provider,
                        feed?.SourceSymbol
                    )
                );
            }
        }

        // Every note the feed quotes against lira, spread or not — the sheet shows a row to fill in, not
        // an empty list the owner has to know to add to. None at all for a shop not in lira (remarks).
        var currencyRates =
            await context.GetPreferredCurrencyAsync(currentUser, cancellationToken) == ValuationRates.SpreadQuoteCurrency
                ? await CurrencyRatesAsync(cancellationToken)
                : [];

        // Through the same fallback the board prices with, so the sheet shows exactly what the has line quotes.
        var pureGold = await rateSheet.PureGoldAsync(cancellationToken);
        var pureGoldRate = new PureGoldRateDto(
            ValuationRates.PureGoldPayableFineness(pureGold, ValuationSide.Buy),
            ValuationRates.PureGoldPayableFineness(pureGold, ValuationSide.Sell)
        );

        return Result.Success(
            new ValuationSettingsDto(goldRates, coinRates, silverBarRates, fineRates, currencyRates, pureGoldRate)
        );
    }

    private async Task<List<CurrencyRateDto>> CurrencyRatesAsync(CancellationToken cancellationToken)
    {
        var saved = await rateSheet.CurrenciesAsync(cancellationToken);

        return ValuationRates
            .SpreadCurrencies.Select(currency =>
                saved.GetValueOrDefault(currency) is { } row
                    ? new CurrencyRateDto(currency, row.BuyMargin, row.SellMargin)
                    : new CurrencyRateDto(currency, 0m, 0m)
            )
            .ToList();
    }

    private static FinenessRateDto Row(IFinenessRate rate) =>
        new(rate.Purity, rate.BuyFineness, rate.SellFineness, rate.PureFineness);
}
