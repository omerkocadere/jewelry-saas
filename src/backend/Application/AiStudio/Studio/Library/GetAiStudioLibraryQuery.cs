using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Library;

/// <summary>
/// Paged render library for the current tenant (newest first), optionally filtered by creative direction,
/// creating user, and favorites. Tenant-scoped: the global tenant filter restricts results to the caller's
/// tenant. Not cached — the background processor adds assets outside the command pipeline, so a cached list
/// would go stale without an invalidation hook.
/// </summary>
public sealed record GetAiStudioLibraryQuery
    : QueryParamsBase,
        IQuery<PaginatedList<AiStudioLibraryItemDto>>,
        ITenantScoped
{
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
    ILocalizer localizer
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
        var paged = await dbContext
            .AiStudioAssets.AsNoTracking()
            .WhereIf(request.CreativeDirectionKey, a => a.Job!.CreativeDirectionKey == request.CreativeDirectionKey!)
            // No null guard on CreatedBy: SQL's IN never matches NULL, so a runner-written (userless) job is
            // already excluded — an explicit IS NOT NULL would only add noise to the predicate.
            .WhereIf(request.CreatedByUserIds, a => request.CreatedByUserIds!.Contains(a.Job!.CreatedBy!.Value))
            // `== true` on purpose: for a nullable struct WhereIf only checks HasValue, so passing the
            // `bool?` straight in would treat an explicit `false` as a filter. Both null and false mean
            // "no constraint" here — unlike Products.IsPublic, where false really is "hidden only".
            .WhereIf(request.FavoritesOnly == true, a => a.IsFavorite)
            .OrderBy(request.OrderBy ?? "Created desc")
            .Select(a => new AiStudioLibraryItemDto
            {
                Id = a.Id,
                JobId = a.JobId,
                VariationNumber = a.VariationNumber,
                IsFavorite = a.IsFavorite,
                IsUpscale = a.Job!.Kind == AiStudioJobKind.Upscale,
                Url = a.AssetKey,
                SourceUrl = a.Job!.SourceImageKey,
                DirectionName = a.Job!.CreativeDirectionKey,
            })
            .PageByAsync(request);

        return paged.Map(item =>
            item with
            {
                Url = assets.GetAssetUrl(item.Url),
                // Defensive: a job with no source key yields null so the card hides the "source" action. Every job
                // that produced an asset does carry one — edit/upscale included — so this should never fire.
                SourceUrl = string.IsNullOrEmpty(item.SourceUrl) ? null : assets.GetAssetUrl(item.SourceUrl),
                // Resolve the direction key to a localized display name (falls back to the key when untranslated,
                // e.g. a since-removed direction on an older asset); empty stays empty so the card hides the badge.
                DirectionName = string.IsNullOrEmpty(item.DirectionName)
                    ? string.Empty
                    : localizer[$"AiStudio.Direction.{item.DirectionName}.DisplayName", item.DirectionName],
            }
        );
    }
}
