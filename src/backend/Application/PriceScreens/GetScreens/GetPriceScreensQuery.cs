using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.GetScreens;

/// <summary>One of the tenant's screens, as the admin list shows it.</summary>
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
    PriceScreenLineKind Kind,
    Karat? Purity,
    SettlementUnit? Currency,
    string? CoinCode
);

/// <summary>The admin screen: the tenant's screens, what any of them can show, and the tenant's logo.</summary>
public sealed record PriceScreenListDto(
    IReadOnlyList<PriceScreenSummaryDto> Screens,
    IReadOnlyList<PriceScreenAssetDto> Assets,
    string? LogoUrl
);

/// <remarks>Not cached: the online badges are the point of the list, and they change by the minute.</remarks>
public sealed record GetPriceScreensQuery : IQuery<PriceScreenListDto>, ITenantScoped;

internal sealed class GetPriceScreensQueryHandler(
    IApplicationDbContext context,
    PriceScreenCatalog catalog,
    PriceScreenSheet sheet,
    TimeProvider time
) : IQueryHandler<GetPriceScreensQuery, PriceScreenListDto>
{
    public async Task<Result<PriceScreenListDto>> Handle(
        GetPriceScreensQuery request,
        CancellationToken cancellationToken
    )
    {
        var onlineSince = time.GetUtcNow() - PriceScreenPresence.OnlineWithin;
        var catalogLines = await catalog.AllAsync(cancellationToken);
        var known = catalogLines.Select(line => line.AssetKey).ToHashSet(StringComparer.Ordinal);

        var saved = await context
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

        // A line the catalog has since dropped — a coin taken out of trade — is no line at all: the board
        // already skips it, and handed to the edit dialog it would come back on the next save and have
        // that save refused, for a key the admin has no box to untick.
        var screens = saved
            .Select(screen => screen with { VisibleAssets = [.. screen.VisibleAssets.Where(known.Contains)] })
            .ToList();

        if (await sheet.TenantAsync(cancellationToken) is not { } tenant)
            return Result.Failure<PriceScreenListDto>(TenantErrors.NotFound);

        // Offered only what a board of this tenant can draw — the board's own rule, so the checklist cannot
        // offer a line no screen would ever show.
        var assets = catalogLines
            .Where(line => tenant.CanDraw(line.Kind, line.Currency))
            .Select(line => new PriceScreenAssetDto(
                line.AssetKey,
                line.Kind,
                line.Purity,
                line.Currency,
                line.CoinCode
            ))
            .ToList();

        return new PriceScreenListDto(screens, assets, sheet.LogoUrl(tenant));
    }
}
