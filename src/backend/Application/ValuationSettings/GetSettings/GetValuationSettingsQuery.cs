using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.GetSettings;

/// <summary>
/// The shop's buying and selling rates for metal — the milyem spread on scrap and the margin over the
/// market quote on coins.
/// </summary>
/// <remarks>
/// Not cacheable. It is read by one settings screen a few times a year, and a stale rate is a shop
/// pricing metal against a number it thinks it changed.
/// </remarks>
public sealed record GetValuationSettingsQuery : IQuery<ValuationSettingsDto>, ITenantScoped;

internal sealed class GetValuationSettingsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetValuationSettingsQuery, ValuationSettingsDto>
{
    public async Task<Result<ValuationSettingsDto>> Handle(
        GetValuationSettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var saved = await context.TenantScrapRates.AsNoTracking().ToDictionaryAsync(r => r.Purity, cancellationToken);

        // Every gold karat, in the order ValuationRates lists them — the defaults are the fallback the
        // pricing path already applies, so the sheet shows exactly what the counter would charge.
        var scrapRates = ValuationRates
            .DefaultScrapRates()
            .Select(fallback =>
                saved.TryGetValue(fallback.Purity, out var rate)
                    ? new ScrapRateDto(rate.Purity, rate.BuyFineness, rate.SellFineness)
                    : new ScrapRateDto(fallback.Purity, fallback.BuyFineness, fallback.SellFineness)
            )
            .ToList();

        var margins = await context.TenantCoinMargins.AsNoTracking().ToDictionaryAsync(m => m.GoldCoinId, cancellationToken);

        // Active coins only: a retired mintage still has movements pointing at it, but nobody is
        // setting a price for a coin the shop no longer trades.
        //
        // RateSymbol comes along so the screen can say which coins a margin will never reach: reşat
        // and hamit are quoted by no provider, so there is nothing for a percentage to widen.
        var coins = await context
            .GoldCoins.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.DisplayOrder)
            .Select(c => new
            {
                c.Id,
                c.Code,
                c.GramWeight,
                c.RateSymbol,
            })
            .ToListAsync(cancellationToken);

        var coinMargins = coins
            .Select(c =>
                margins.TryGetValue(c.Id, out var margin)
                    ? new CoinMarginDto(
                        c.Id,
                        c.Code,
                        c.GramWeight,
                        margin.BuyMarginPercent,
                        margin.SellMarginPercent,
                        c.RateSymbol is not null
                    )
                    : new CoinMarginDto(c.Id, c.Code, c.GramWeight, 0m, 0m, c.RateSymbol is not null)
            )
            .ToList();

        return Result.Success(new ValuationSettingsDto(scrapRates, coinMargins));
    }
}
