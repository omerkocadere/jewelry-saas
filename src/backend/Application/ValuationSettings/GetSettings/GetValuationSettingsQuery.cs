using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.GetSettings;

/// <summary>
/// The shop's own board: what it counts scrap and bullion at, and what it says a gram of fine metal
/// costs.
/// </summary>
/// <remarks>
/// <para>Not cacheable. It is read by one settings screen a few times a year, and a stale rate is a
/// shop pricing metal against a number it thinks it changed.</para>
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
/// </remarks>
public sealed record GetValuationSettingsQuery : IQuery<ValuationSettingsDto>, ITenantScoped;

internal sealed class GetValuationSettingsQueryHandler(TenantRateSheet rateSheet, IExchangeRateService exchangeRates)
    : IQueryHandler<GetValuationSettingsQuery, ValuationSettingsDto>
{
    public async Task<Result<ValuationSettingsDto>> Handle(
        GetValuationSettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var savedScrap = await rateSheet.ScrapAsync(cancellationToken);
        var savedBars = await rateSheet.BarsAsync(cancellationToken);
        var savedFine = await rateSheet.FineRatesAsync(cancellationToken);

        // Every hallmark, in the order ValuationRates lists them — the defaults are the fallback the
        // pricing path already applies, so the sheet shows exactly what the counter would charge.
        var scrapRates = ValuationRates
            .DefaultScrapRates()
            .Select(fallback => Row(savedScrap.GetValueOrDefault(fallback.Purity) ?? fallback))
            .ToList();

        var barRates = ValuationRates
            .DefaultBarRates()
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
                        feed?.AsOf
                    )
                );
            }
        }

        return Result.Success(new ValuationSettingsDto(scrapRates, barRates, fineRates));
    }

    private static ScrapRateDto Row(TenantScrapRate rate) =>
        new(rate.Purity, rate.BuyFineness, rate.SellFineness, rate.PureFineness);

    private static BarRateDto Row(TenantBarRate rate) => new(rate.Purity, rate.PureFineness);
}
