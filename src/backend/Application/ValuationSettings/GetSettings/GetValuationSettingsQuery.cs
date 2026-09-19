using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.GetSettings;

/// <summary>
/// The shop's milyem sheet for scrap — what it pays for a gram, what it charges for one, and what it
/// counts one as.
/// </summary>
/// <remarks>
/// <para>Not cacheable. It is read by one settings screen a few times a year, and a stale rate is a
/// shop pricing metal against a number it thinks it changed.</para>
///
/// <para><b>The saved rows come through <see cref="TenantRateSheet"/>, never off the context.</b> The
/// global tenant filter's null-tenant arm returns every shop's rows, which keyed by hallmark is a
/// duplicate-key throw — see that class for the rule in full. TenantAdmin-only endpoints keep a null
/// tenant out today; the sheet is what makes that a property of the read rather than of the route.</para>
/// </remarks>
public sealed record GetValuationSettingsQuery : IQuery<ValuationSettingsDto>, ITenantScoped;

internal sealed class GetValuationSettingsQueryHandler(TenantRateSheet rateSheet)
    : IQueryHandler<GetValuationSettingsQuery, ValuationSettingsDto>
{
    public async Task<Result<ValuationSettingsDto>> Handle(
        GetValuationSettingsQuery request,
        CancellationToken cancellationToken
    )
    {
        var saved = await rateSheet.ScrapAsync(cancellationToken);

        // Every gold karat, in the order ValuationRates lists them — the defaults are the fallback the
        // pricing path already applies, so the sheet shows exactly what the counter would charge.
        var scrapRates = ValuationRates
            .DefaultScrapRates()
            .Select(fallback => Row(saved.GetValueOrDefault(fallback.Purity) ?? fallback))
            .ToList();

        return Result.Success(new ValuationSettingsDto(scrapRates));
    }

    private static ScrapRateDto Row(TenantScrapRate rate) =>
        new(rate.Purity, rate.BuyFineness, rate.SellFineness, rate.PureFineness);
}
