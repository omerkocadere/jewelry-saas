using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Library;

/// <summary>
/// Paged render library for the current tenant (newest first), optionally filtered by scene tile. Tenant-scoped:
/// the global tenant filter restricts results to the caller's tenant. Not cached — the background processor
/// adds assets outside the command pipeline, so a cached list would go stale without an invalidation hook.
/// </summary>
public sealed record GetAiStudioLibraryQuery
    : QueryParamsBase,
        IQuery<PaginatedList<AiStudioLibraryItemDto>>,
        ITenantScoped
{
    public int? SceneFamilyId { get; init; }

    /// <summary>When true, returns only starred variations. Default false (the full library).</summary>
    public bool FavoritesOnly { get; init; }
}

internal sealed class GetAiStudioLibraryQueryHandler(IApplicationDbContext dbContext, IAiStudioAssetService assets)
    : IQueryHandler<GetAiStudioLibraryQuery, PaginatedList<AiStudioLibraryItemDto>>
{
    public async Task<Result<PaginatedList<AiStudioLibraryItemDto>>> Handle(
        GetAiStudioLibraryQuery request,
        CancellationToken cancellationToken
    )
    {
        // Project directly to DTO in SQL (EF turns a.Job!.SceneFamilyId into a JOIN — no Include needed).
        // Url temporarily holds AssetKey; CloudFront signing is not SQL-translatable and runs in memory below.
        var paged = await dbContext
            .AiStudioAssets.AsNoTracking()
            .WhereIf(request.SceneFamilyId, a => a.Job!.SceneFamilyId == request.SceneFamilyId!.Value)
            .WhereIf(request.FavoritesOnly, a => a.IsFavorite)
            .OrderBy(request.OrderBy ?? "Created desc")
            .Select(a => new AiStudioLibraryItemDto
            {
                Id = a.Id,
                JobId = a.JobId,
                VariationNumber = a.VariationNumber,
                Role = a.Role,
                IsFavorite = a.IsFavorite,
                IsUpscale = a.Job!.Kind == AiStudioJobKind.Upscale,
                Url = a.AssetKey,
            })
            .PageByAsync(request);

        return paged.Map(item => item with { Url = assets.GetAssetUrl(item.Url) });
    }
}
