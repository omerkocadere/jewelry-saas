using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.GetSettings;

/// <summary>
/// The shop's milyem sheet for scrap — what it pays for a gram, what it charges for one, and what it
/// counts one as.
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
            .Select(fallback => Row(saved.GetValueOrDefault(fallback.Purity) ?? fallback))
            .ToList();

        return Result.Success(new ValuationSettingsDto(scrapRates));
    }

    private static ScrapRateDto Row(TenantScrapRate rate) =>
        new(rate.Purity, rate.BuyFineness, rate.SellFineness, rate.PureFineness);
}
