using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Get;

/// <summary>
/// The tenant-facing inspiration gallery: active curated looks, most-used first, optionally narrowed to one
/// creative direction or to the calling tenant's own favorites.
///
/// <para><see cref="ITenantScoped"/> even though the gallery itself is platform-owned and shared: the FAVORITE
/// half of every row is per-tenant, so a caller with no tenant context would silently read no stars at all. The
/// behaviour turns that into an explicit failure instead.</para>
///
/// <para>Not cached, and it must not become cacheable: <c>UseCount</c> is bumped with
/// <c>ExecuteUpdateAsync</c>, which runs outside the cache-invalidation pipeline entirely, so a cached list would
/// freeze the most-used ordering permanently. <c>IsFavorite</c> is per-tenant on top of that.</para>
/// </summary>
public sealed record GetAiStudioInspirationsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<AiStudioInspirationDto>>,
        ITenantScoped
{
    /// <summary>Narrow to one creative direction (scene). Null = every scene.</summary>
    public string? CreativeDirectionKey { get; init; }

    /// <summary>Only inspirations the CALLING tenant has starred. Null/false = the whole gallery.</summary>
    public bool? FavoritesOnly { get; init; }

    /// <summary>Only inspirations added within <see cref="AiStudioInspiration.RecentWindow"/>. Null/false = every
    /// age. Combines with the other two filters rather than replacing them — the caller decides whether that is a
    /// combination worth offering.</summary>
    public bool? RecentOnly { get; init; }
}

internal sealed class GetAiStudioInspirationsQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ILocalizer localizer,
    TimeProvider timeProvider
) : IQueryHandler<GetAiStudioInspirationsQuery, PaginatedList<AiStudioInspirationDto>>
{
    public async Task<Result<PaginatedList<AiStudioInspirationDto>>> Handle(
        GetAiStudioInspirationsQuery request,
        CancellationToken cancellationToken
    )
    {
        // No `Where(f => f.TenantId == …)`: AiStudioInspirationFavorite is ITenantEntity, so the global filter
        // already narrows this to the caller's rows and a hand-written predicate would only double-filter.
        // That filter is `CurrentTenantId == null || …`, so it is a no-op for a null tenant — what stops that
        // here is the query being ITenantScoped, which makes TenantValidationBehaviour reject a null tenant
        // before the handler runs. Drop that marker and every tenant's stars would count as this one's.
        var favoriteIds = dbContext.AiStudioInspirationFavorites;

        // Evaluated once, here, so every row on the page is measured against the same instant — reading the clock
        // inside the predicate would also make it untranslatable.
        var recentCutoff = timeProvider.GetUtcNow() - AiStudioInspiration.RecentWindow;

        var paged = await dbContext
            .AiStudioInspirations.AsNoTracking()
            // De-listed rows stay resolvable for existing jobs but never appear in the gallery.
            .Where(i => i.IsActive)
            .WhereIf(request.CreativeDirectionKey, i => i.CreativeDirectionKey == request.CreativeDirectionKey!)
            // `== true` on purpose: WhereIf on a nullable struct only checks HasValue, so passing the bool?
            // straight in would treat an explicit `false` as a filter. Null and false both mean "no constraint".
            .WhereIf(request.FavoritesOnly == true, i => favoriteIds.Any(f => f.InspirationId == i.Id))
            // Same `== true` reasoning as above.
            .WhereIf(request.RecentOnly == true, i => i.Created >= recentCutoff)
            // Most-used first — the default the gallery is designed around. Id desc breaks the ties, which
            // means newest first among equally-used looks, and it also keeps the page boundary stable: without
            // a total order, two pages of an infinite scroll can repeat or skip a row.
            .OrderBy(request.OrderBy ?? "UseCount desc, Id desc")
            .Select(i => new AiStudioInspirationDto
            {
                Id = i.Id,
                Url = i.AssetKey,
                SourceUrl = i.SourceAssetKey,
                Title = i.Title,
                UseCount = i.UseCount,
                DirectionName = i.CreativeDirectionKey,
                IsFavorite = favoriteIds.Any(f => f.InspirationId == i.Id),
            })
            .PageByAsync(request);

        // CloudFront signing and culture localization are not SQL-translatable, so they run in memory here —
        // same shape as the library query. SourceUrl carries a KEY out of SQL and a URL out of here, exactly like
        // Url does; the null check is what keeps a row with no before-image from being handed a signed URL for the
        // empty key.
        return paged.Map(item =>
            item with
            {
                Url = assets.GetAssetUrl(item.Url),
                SourceUrl = assets.GetAssetUrlOrNull(item.SourceUrl),
                DirectionName = localizer.DirectionDisplayName(item.DirectionName),
            }
        );
    }
}
