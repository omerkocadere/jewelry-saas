using KuyumSmart.Application.PriceScreens.Common;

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
/// <para>Asked under the person's own session, so the subscription middleware has already let them in —
/// unlike a TV, which has no session to be let in by. Not a cacheable query, for the TV query's reasons:
/// its halves cache on their own terms, and the answer carries the server's clock.</para>
/// </remarks>
public sealed record GetLivePricesQuery : IQuery<PriceScreenDto>, ITenantScoped;

internal sealed class GetLivePricesQueryHandler(
    PriceScreenSheet sheet,
    PriceScreenQuotes quotes,
    ICloudFrontSigningService urlSigner,
    TimeProvider timeProvider
) : IQueryHandler<GetLivePricesQuery, PriceScreenDto>
{
    public async Task<Result<PriceScreenDto>> Handle(GetLivePricesQuery request, CancellationToken cancellationToken)
    {
        var shop = await sheet.ShopAsync(cancellationToken);
        var prices = await quotes.ForAsync(shop.QuoteCurrency, cancellationToken);

        // Signed at draw time, not cached with the settings: a signature expires daily, the settings do not.
        var logoUrl = shop.LogoKey is { } key ? urlSigner.GetSignedUrl(key) : null;

        return PriceScreenBoard.ComposeShop(shop, prices, logoUrl, timeProvider.GetUtcNow());
    }
}
