using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Get;

/// <summary>
/// Which slice of the gallery to serve, and in which order. One field rather than a pair of independent
/// <c>bool?</c> flags, because the three are mutually exclusive views and the flags could be combined into
/// states nothing on screen can reach ("favorites and newest at once" was legal and meaningless).
/// </summary>
public enum AiStudioInspirationView
{
    /// <summary>The whole gallery, most-used first — the default the browsing experience is built around.</summary>
    All = 0,

    /// <summary>The whole gallery in the curator's own order. No date filter: the curator decides what leads,
    /// and promotion puts the newest look at position 1 by itself.</summary>
    Newest = 1,

    /// <summary>Only what the calling tenant has starred, most recently starred first.</summary>
    Favorites = 2,
}

/// <summary>
/// The tenant-facing inspiration gallery: active curated looks, in one of three views, optionally narrowed to a
/// single creative direction.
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
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("sortOrder", "title", "useCount", "created");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    /// <summary>Narrow to one creative direction (scene). Null = every scene. Combines with the view.</summary>
    public string? CreativeDirectionKey { get; init; }

    /// <summary>Which view to serve. Defaults to <see cref="AiStudioInspirationView.All"/>.</summary>
    public AiStudioInspirationView View { get; init; }
}

internal sealed class GetAiStudioInspirationsQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ILocalizer localizer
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

        var filtered = dbContext
            .AiStudioInspirations.AsNoTracking()
            // De-listed rows stay resolvable for existing jobs but never appear in the gallery.
            .Where(i => i.IsActive)
            .WhereIf(request.CreativeDirectionKey, i => i.CreativeDirectionKey == request.CreativeDirectionKey!)
            .WhereIf(
                request.View == AiStudioInspirationView.Favorites,
                i => favoriteIds.Any(f => f.InspirationId == i.Id)
            );

        // One ordering per view. Written as real LINQ rather than a dynamic sort string because the favorites
        // view orders by a column on the JOIN table, which that string cannot name. Every branch ends in Id: a
        // total order is what keeps two pages of an infinite scroll from repeating or skipping a row.
        //
        // A caller-supplied sort replaces the default outright rather than layering on top of it — chaining a
        // second OrderBy would leave the default's keys trailing in the SQL and quietly outrank nothing.
        IQueryable<AiStudioInspiration> ordered = !string.IsNullOrWhiteSpace(request.OrderBy)
            ? filtered.OrderBy(request.OrderBy, GetAiStudioInspirationsQuery.Sorts)
            : request.View switch
            {
                // Most recently starred first — "what I just saved", not "what everyone uses".
                AiStudioInspirationView.Favorites => filtered
                    .OrderByDescending(i =>
                        favoriteIds.Where(f => f.InspirationId == i.Id).Select(f => f.FavoritedAt).FirstOrDefault()
                    )
                    .ThenByDescending(i => i.Id),

                // The curator's order, nothing above it. This is the view that keeps the gallery from ossifying:
                // a most-used ordering feeds on itself, so a newly curated look would otherwise start at zero uses
                // and never be seen. Promotion writes new rows at position 1, so this leads with the newest.
                AiStudioInspirationView.Newest => filtered.OrderBy(i => i.SortOrder).ThenByDescending(i => i.Id),

                // Most-used first, with the curator's order breaking the ties — which is where it does its work,
                // since everything freshly promoted sits at zero uses together.
                _ => filtered.OrderByDescending(i => i.UseCount).ThenBy(i => i.SortOrder).ThenByDescending(i => i.Id),
            };

        var paged = await ordered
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
            .PageByAsync(request, cancellationToken);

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
