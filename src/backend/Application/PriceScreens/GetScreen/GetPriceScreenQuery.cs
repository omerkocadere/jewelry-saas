using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;

namespace KuyumSmart.Application.PriceScreens.GetScreen;

/// <summary>What a paired TV shows right now.</summary>
/// <remarks>
/// Asked by the TV itself, under its own screen cookie — the principal carries the tenant and the screen,
/// and no user. Not a cacheable query: the two halves it joins cache on their own terms (the settings by
/// tag, the prices by rate copy and margin version), and the answer carries the server's clock.
/// </remarks>
public sealed record GetPriceScreenQuery(int ScreenId) : IQuery<PriceScreenDto>, ITenantScoped;

internal sealed class GetPriceScreenQueryHandler(
    PriceScreenSheet sheet,
    PriceScreenQuotes quotes,
    TimeProvider timeProvider
) : IQueryHandler<GetPriceScreenQuery, PriceScreenDto>
{
    public async Task<Result<PriceScreenDto>> Handle(GetPriceScreenQuery request, CancellationToken cancellationToken)
    {
        if (await sheet.IsPausedAsync(cancellationToken))
            return Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive);

        if (await sheet.ForAsync(request.ScreenId, cancellationToken) is not { } config)
            return Result.Failure<PriceScreenDto>(PriceScreenErrors.NotFound(request.ScreenId));

        var prices = await quotes.ForAsync(config.Tenant.QuoteCurrency, cancellationToken);

        return PriceScreenBoard.Compose(config, prices, sheet.LogoUrl(config.Tenant), timeProvider.GetUtcNow());
    }
}
