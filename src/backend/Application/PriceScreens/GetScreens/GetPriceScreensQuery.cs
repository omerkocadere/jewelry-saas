using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.GetScreens;

/// <summary>One of the shop's screens, as the admin list shows it.</summary>
/// <param name="LastSeenAt">When the TV last connected or checked in. <c>null</c>: never connected.</param>
/// <param name="IsOnline">Whether the TV is connected now — judged here, by the server's clock and the
/// interval its stream checks in at (<see cref="PriceScreenPresence"/>), not by the phone reading the list.</param>
public sealed record PriceScreenSummaryDto(
    int Id,
    string Name,
    int StoreId,
    string StoreName,
    PriceScreenTheme Theme,
    string? Announcement,
    IReadOnlyList<string> VisibleAssets,
    DateTimeOffset? LastSeenAt,
    bool IsOnline
);

/// <summary>Something a screen can show — a row in the edit dialog's checklist, in a board's order.</summary>
/// <param name="CoinCode">The coin's catalog code, for its name.</param>
public sealed record PriceScreenAssetDto(
    string AssetKey,
    ValuableKind Kind,
    Karat? Purity,
    SettlementUnit? Currency,
    string? CoinCode
);

/// <summary>The admin screen: the shop's screens, what any of them can show, and the shop's logo.</summary>
public sealed record PriceScreenListDto(
    IReadOnlyList<PriceScreenSummaryDto> Screens,
    IReadOnlyList<PriceScreenAssetDto> Assets,
    string? LogoUrl
);

/// <remarks>Not cached: the online badges are the point of the list, and they change by the minute.</remarks>
public sealed record GetPriceScreensQuery : IQuery<PriceScreenListDto>, ITenantScoped;

internal sealed class GetPriceScreensQueryHandler(
    IApplicationDbContext context,
    PriceBoardCatalog catalog,
    ICloudFrontSigningService urlSigner,
    ICurrentUser currentUser,
    TimeProvider time
) : IQueryHandler<GetPriceScreensQuery, PriceScreenListDto>
{
    public async Task<Result<PriceScreenListDto>> Handle(GetPriceScreensQuery request, CancellationToken cancellationToken)
    {
        var onlineSince = time.GetUtcNow() - PriceScreenPresence.OnlineWithin;

        var screens = await context
            .PriceScreens.AsNoTracking()
            .OrderBy(s => s.Store!.Name)
            .ThenBy(s => s.Name)
            .Select(s => new PriceScreenSummaryDto(
                s.Id,
                s.Name,
                s.StoreId,
                s.Store!.Name,
                s.Theme,
                s.Announcement,
                s.VisibleAssets,
                s.LastSeenAt,
                s.LastSeenAt >= onlineSince
            ))
            .ToListAsync(cancellationToken);

        var logoKey = await context
            .Tenants.AsNoTracking()
            .Where(t => t.Id == currentUser.TenantId)
            .Select(t => t.LogoImageKey)
            .SingleOrDefaultAsync(cancellationToken);

        var quoteCurrency =
            await context
                .TenantSettings.AsNoTracking()
                .Select(s => (DisplayCurrency?)s.PreferredCurrency)
                .SingleOrDefaultAsync(cancellationToken)
            ?? DisplayCurrency.TRY;

        // The shop's own currency against itself is never on a screen, so it is not offered either.
        var assets = (await catalog.AllAsync(cancellationToken))
            .Where(entry => entry.Asset.Currency?.ToDisplayCurrency() != quoteCurrency)
            .Select(entry => new PriceScreenAssetDto(
                entry.Asset.AssetKey,
                entry.Asset.Kind,
                entry.Asset.Purity,
                entry.Asset.Currency,
                entry.CoinCode
            ))
            .ToList();

        return new PriceScreenListDto(screens, assets, logoKey is null ? null : urlSigner.GetSignedUrl(logoKey));
    }
}
