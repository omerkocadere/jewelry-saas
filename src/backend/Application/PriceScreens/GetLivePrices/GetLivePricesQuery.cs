using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.PriceScreens.GetLivePrices;

/// <summary>The shop's live prices, for its own people in the app: the price board with no TV behind it.</summary>
/// <remarks>
/// <para><b>The same prices as every TV of the shop.</b> Read through the same door — the counter's
/// engine, cached once per rate copy and margin version — so a person at a desk and the TV in the window
/// can never read two figures for one line.</para>
///
/// <para><b>The lines a new screen shows, no screen.</b> Nobody chose what this board shows, so it shows what
/// a freshly paired TV would (<see cref="PriceScreenDefaults"/>); the notes still wait for the shop's accepted
/// currency notice.</para>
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
    IGoldCoinCatalog coinCatalog,
    TimeProvider timeProvider
) : IQueryHandler<GetLivePricesQuery, PriceScreenDto>
{
    public async Task<Result<PriceScreenDto>> Handle(GetLivePricesQuery request, CancellationToken cancellationToken)
    {
        if (await sheet.IsPausedAsync(cancellationToken))
            return Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive);

        if (await sheet.ShopAsync(cancellationToken) is not { } shop)
            return Result.Failure<PriceScreenDto>(TenantErrors.NotFound);

        var prices = await quotes.ForAsync(shop.QuoteCurrency, cancellationToken);

        var lines = PriceScreenDefaults.VisibleAssets((await coinCatalog.AllAsync(cancellationToken)).Values);

        return PriceScreenBoard.ComposeShop(shop, prices, lines, sheet.LogoUrl(shop), timeProvider.GetUtcNow());
    }
}
