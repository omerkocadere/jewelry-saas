using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.PriceScreens.GetLivePrices;

/// <summary>The shop's live prices, for its own people in the app: the price board with no TV behind it.</summary>
/// <remarks>
/// <para><b>The same prices as every TV of the shop.</b> Read through the same door — the counter's
/// engine, cached once per rate copy and margin version — so a person at a desk and the TV in the window
/// can never read two figures for one line.</para>
///
/// <para><b>Every line, no screen.</b> Nobody chose what this board shows, so it shows everything the
/// counter prices; the notes still wait for the shop's accepted currency notice.</para>
///
/// <para><b>The TV's pause, on every tick.</b> The subscription middleware sees only the moment the page
/// connects; a stream then runs for hours. So the shop's standing is read here, as the TV query reads it:
/// a suspended shop still sees its prices, one down to its payment page stops on the next tick. Not a
/// cacheable query, for the TV query's reasons: its halves cache on their own terms, and the answer carries
/// the server's clock.</para>
/// </remarks>
public sealed record GetLivePricesQuery : IQuery<PriceScreenDto>, ITenantScoped;

internal sealed class GetLivePricesQueryHandler(
    PriceScreenSheet sheet,
    PriceScreenQuotes quotes,
    ICloudFrontSigningService urlSigner,
    ISubscriptionStatusService subscriptions,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetLivePricesQuery, PriceScreenDto>
{
    public async Task<Result<PriceScreenDto>> Handle(GetLivePricesQuery request, CancellationToken cancellationToken)
    {
        var status = await subscriptions.GetStatusAsync(currentUser.TenantId!.Value, cancellationToken);
        if (status is { AccessLevel: AccessLevel.PaymentOnly, IsVip: false })
            return Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive);

        var shop = await sheet.ShopAsync(cancellationToken);
        var prices = await quotes.ForAsync(shop.QuoteCurrency, cancellationToken);

        // Signed at draw time, not cached with the settings: a signature expires daily, the settings do not.
        var logoUrl = shop.LogoKey is { } key ? urlSigner.GetSignedUrl(key) : null;

        return PriceScreenBoard.ComposeShop(shop, prices, logoUrl, timeProvider.GetUtcNow());
    }
}
