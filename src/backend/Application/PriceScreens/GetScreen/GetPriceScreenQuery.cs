using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.PriceScreens.GetScreen;

/// <summary>What a paired TV shows right now.</summary>
/// <remarks>
/// Asked by the TV itself, under its own screen cookie — the principal carries the shop and the screen,
/// and no user. Not a cacheable query: the two halves it joins cache on their own terms (the settings by
/// tag, the prices by rate copy and margin version), and the answer carries the server's clock.
/// </remarks>
public sealed record GetPriceScreenQuery(int ScreenId) : IQuery<PriceScreenDto>, ITenantScoped;

internal sealed class GetPriceScreenQueryHandler(
    PriceScreenSheet sheet,
    PriceScreenQuotes quotes,
    ICloudFrontSigningService urlSigner,
    ISubscriptionStatusService subscriptions,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetPriceScreenQuery, PriceScreenDto>
{
    public async Task<Result<PriceScreenDto>> Handle(GetPriceScreenQuery request, CancellationToken cancellationToken)
    {
        // The screen's requests never pass SubscriptionStatusMiddleware as the shop — that middleware reads
        // the staff session, and a TV has none — so the pause is decided here. Read-only is a suspended
        // shop that can still look: its screen still shows. Payment-only is a shop down to its payment page.
        var status = await subscriptions.GetStatusAsync(currentUser.TenantId!.Value, cancellationToken);
        if (status is { AccessLevel: AccessLevel.PaymentOnly, IsVip: false })
            return Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive);

        if (await sheet.ForAsync(request.ScreenId, cancellationToken) is not { } config)
            return Result.Failure<PriceScreenDto>(PriceScreenErrors.NotFound(request.ScreenId));

        var prices = await quotes.ForAsync(config.Shop.QuoteCurrency, cancellationToken);

        // Signed at draw time, not cached with the settings: a signature expires daily, the settings do not.
        var logoUrl = config.Shop.LogoKey is { } key ? urlSigner.GetSignedUrl(key) : null;

        return PriceScreenBoard.Compose(config, prices, logoUrl, timeProvider.GetUtcNow());
    }
}
