using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.GetCoinRates;

/// <summary>
/// The shop's sarrafiye sheet — three has multipliers for every coin it trades.
/// </summary>
/// <remarks>
/// <para><b>Complete, never sparse.</b> Every active coin comes back whether or not the tenant has
/// saved a row for it, with the catalog convention standing in on all three figures. A screen that had
/// to distinguish "not configured" from "configured at the market figure" would make the jeweler
/// discover a missing row by finding a price they did not expect.</para>
///
/// <para><b>Active coins only.</b> A retired mintage still has movements pointing at it, but nobody is
/// setting a multiplier for a coin the shop no longer trades.</para>
///
/// <para>Not cacheable, the same call as <c>GetValuationSettingsQuery</c>: it is read by one settings
/// screen a few times a year, and a stale multiplier is a shop pricing coins against a number it
/// thinks it changed.</para>
///
/// <para><b>The saved rows come through <see cref="TenantRateSheet"/>, never off the context.</b> The
/// global tenant filter's null-tenant arm returns every shop's rows, which keyed by coin is a
/// duplicate-key throw — see that class for the rule in full. TenantAdmin-only endpoints keep a null
/// tenant out today; the sheet is what makes that a property of the read rather than of the route.</para>
/// </remarks>
public sealed record GetCoinRatesQuery : IQuery<IReadOnlyList<CoinRateDto>>, ITenantScoped;

internal sealed class GetCoinRatesQueryHandler(IApplicationDbContext context, TenantRateSheet rateSheet)
    : IQueryHandler<GetCoinRatesQuery, IReadOnlyList<CoinRateDto>>
{
    public async Task<Result<IReadOnlyList<CoinRateDto>>> Handle(
        GetCoinRatesQuery request,
        CancellationToken cancellationToken
    )
    {
        var saved = await rateSheet.CoinsAsync(cancellationToken);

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

        var rates = coins
            .Select(coin =>
            {
                var rate = saved.GetValueOrDefault(coin.Id);

                return new CoinRateDto(
                    coin.Id,
                    coin.Code,
                    ValuationRates.CoinPureGoldGrams(coin, rate),
                    ValuationRates.CoinPayablePureGoldGrams(coin, rate, ValuationSide.Buy),
                    ValuationRates.CoinPayablePureGoldGrams(coin, rate, ValuationSide.Sell)
                );
            })
            .ToList();

        return Result.Success<IReadOnlyList<CoinRateDto>>(rates);
    }
}
