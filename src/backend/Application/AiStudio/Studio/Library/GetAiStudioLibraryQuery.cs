using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Library;

/// <summary>
/// Paged render library (newest first), optionally filtered by creative direction, creating user, and favorites.
/// Tenant-scoped: the global tenant filter restricts results to the caller's tenant. Not cached — the background
/// processor adds assets outside the command pipeline, so a cached list would go stale without an invalidation
/// hook.
/// <para>Also the SuperAdmin's platform-wide view: the platform scope reads across shops (<c>AcrossShops()</c>),
/// so with no <see cref="TenantId"/> given they see every tenant's library at once (each row labelled by
/// <see cref="AiStudioLibraryItemDto.TenantName"/>) and can narrow to one tenant at will.</para>
/// </summary>
public sealed record GetAiStudioLibraryQuery
    : QueryParamsBase,
        IQuery<PaginatedList<AiStudioLibraryItemDto>>,
        ITenantScoped,
        IOpenToSuperAdmin
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("created");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    /// <summary>Narrows to one tenant. Optional — null means "every tenant the caller may see", which is the
    /// caller's own tenant for everyone except SuperAdmin.
    /// <para><b>This can never widen, and that is structural rather than a trust check.</b> Only the platform scope
    /// lifts the tenant filter; for a shop it stays on and is ANDed with this predicate, so a TenantAdmin of tenant
    /// 7 asking for tenant 9 gets <c>TenantId = 7 AND TenantId = 9</c> → zero rows.</para></summary>
    public int? TenantId { get; init; }

    public string? CreativeDirectionKey { get; init; }

    /// <summary>Filter to variations whose OWNING JOB was created by any of these users. Targets Job.CreatedBy,
    /// not Asset.CreatedBy: assets are written by the background runner (no user context) so Asset.CreatedBy is
    /// null, whereas the job is created in the requesting user's context. Null/empty = every creator.</summary>
    public int[]? CreatedByUserIds { get; init; }

    /// <summary>Only starred variations. Null = the full library.</summary>
    public bool? FavoritesOnly { get; init; }
}

internal sealed class GetAiStudioLibraryQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ILocalizer localizer,
    ICurrentUser currentUser
) : IQueryHandler<GetAiStudioLibraryQuery, PaginatedList<AiStudioLibraryItemDto>>
{
    public async Task<Result<PaginatedList<AiStudioLibraryItemDto>>> Handle(
        GetAiStudioLibraryQuery request,
        CancellationToken cancellationToken
    )
    {
        // Project directly to DTO in SQL (EF turns a.Job!.* into a JOIN — no Include needed). Url / SourceUrl /
        // DirectionName temporarily hold the raw asset key / source key / direction KEY; CloudFront signing and
        // culture localization are not SQL-translatable and run in memory below.
        // Across shops for the platform: the tenant filter lifted by name, so it reaches the Job join too, and the
        // SOFT-DELETE filter stays on — an unnamed ignore would resurrect every deleted variation into the library.
        var library = dbContext.DataScope.IsPlatform
            ? dbContext.AiStudioAssets.AcrossShops()
            : dbContext.AiStudioAssets;

        var paged = await library
            .AsNoTracking()
            // Narrowing only — see the property's doc for why this cannot widen.
            .WhereIf(request.TenantId, a => a.TenantId == request.TenantId!.Value)
            .WhereIf(request.CreativeDirectionKey, a => a.Job!.CreativeDirectionKey == request.CreativeDirectionKey!)
            // No null guard on CreatedBy: SQL's IN never matches NULL, so a runner-written (userless) job is
            // already excluded — an explicit IS NOT NULL would only add noise to the predicate.
            .WhereIf(request.CreatedByUserIds, a => request.CreatedByUserIds!.Contains(a.Job!.CreatedBy!.Value))
            // `== true` on purpose: for a nullable struct WhereIf only checks HasValue, so passing the
            // `bool?` straight in would treat an explicit `false` as a filter. Both null and false mean
            // "no constraint" here — unlike Products.IsPublic, where false really is "hidden only".
            .WhereIf(request.FavoritesOnly == true, a => a.IsFavorite)
            .OrderBy(request.OrderBy ?? "created desc", GetAiStudioLibraryQuery.Sorts)
            .Select(a => new AiStudioLibraryItemDto
            {
                Id = a.Id,
                JobId = a.JobId,
                VariationNumber = a.VariationNumber,
                IsFavorite = a.IsFavorite,
                IsUpscale = a.Job!.Kind == AiStudioJobKind.Upscale,
                Url = a.AssetKey,
                SourceUrl = a.Job.SourceImageKey,
                DirectionName = a.Job.CreativeDirectionKey,
                // Correlated subquery rather than a navigation: AiStudioAsset has no FK to Tenants and must not
                // gain one (an FK on an existing table risks failing on any orphaned TenantId, for zero
                // behavioural gain). Tenant is not ITenantEntity, so only the soft-delete filter applies — a
                // deleted tenant yields null, which behaves like a LEFT JOIN and can never drop an asset row.
                TenantName = dbContext.Tenants.Where(t => t.Id == a.TenantId).Select(t => t.Name).FirstOrDefault(),
                // Same shape: a correlated subquery rather than a navigation, since AiStudioInspiration.SourceAssetId
                // is a plain scalar with no FK (see its own doc — the inspiration must outlive the source asset).
                // EF turns this into a correlated EXISTS-style scalar subquery, one query, no join fan-out.
                InspirationId = dbContext
                    .AiStudioInspirations.Where(i => i.SourceAssetId == a.Id)
                    .Select(i => (int?)i.Id)
                    .FirstOrDefault(),
            })
            .PageByAsync(request, cancellationToken);

        return paged.Map(item =>
            item with
            {
                Url = assets.GetAssetUrl(item.Url),
                // Defensive: a job with no source key yields null so the card hides the "source" action. Every job
                // that produced an asset does carry one — edit/upscale included — so this should never fire.
                SourceUrl = assets.GetAssetUrlOrNull(item.SourceUrl),
                // Empty stays empty so the card hides the badge; a since-removed direction keeps its raw key.
                DirectionName = localizer.DirectionDisplayName(item.DirectionName),
                // Stripped here, at the boundary, rather than branched inside the projection: the wire contract
                // then cannot carry a field the DTO documents as SuperAdmin-only, whatever the query did.
                TenantName = currentUser.IsSuperAdmin ? item.TenantName : null,
                InspirationId = currentUser.IsSuperAdmin ? item.InspirationId : null,
            }
        );
    }
}
