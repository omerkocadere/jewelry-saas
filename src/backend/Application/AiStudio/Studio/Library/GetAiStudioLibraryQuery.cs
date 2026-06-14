using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Library;

/// <summary>
/// Paged render library for the current tenant (newest first), optionally filtered by preset. Tenant-scoped:
/// the global tenant filter restricts results to the caller's tenant. Not cached — the background processor
/// adds assets outside the command pipeline, so a cached list would go stale without an invalidation hook.
/// </summary>
public sealed record GetAiStudioLibraryQuery
    : QueryParamsBase,
        IQuery<PaginatedList<AiStudioLibraryItemDto>>,
        ITenantScoped
{
    public int? PresetId { get; init; }
}

internal sealed class GetAiStudioLibraryQueryHandler(IApplicationDbContext dbContext, IAiStudioAssetService assets)
    : IQueryHandler<GetAiStudioLibraryQuery, PaginatedList<AiStudioLibraryItemDto>>
{
    public async Task<Result<PaginatedList<AiStudioLibraryItemDto>>> Handle(
        GetAiStudioLibraryQuery request,
        CancellationToken cancellationToken
    )
    {
        // Project directly to DTO in SQL (EF turns a.Job!.PresetId into a JOIN — no Include needed).
        // Url temporarily holds AssetKey; CloudFront signing is not SQL-translatable and runs in memory below.
        var paged = await dbContext
            .AiStudioAssets.AsNoTracking()
            .WhereIf(request.PresetId, a => a.Job!.PresetId == request.PresetId!.Value)
            .OrderBy(request.OrderBy ?? "Created desc")
            .Select(a => new AiStudioLibraryItemDto
            {
                Id = a.Id,
                JobId = a.JobId,
                PresetId = a.Job!.PresetId,
                VariationIndex = a.VariationIndex,
                Url = a.AssetKey,
                Created = a.Created,
            })
            .PageByAsync(request);

        return paged.Map(item => item with { Url = assets.GetAssetUrl(item.Url) });
    }
}
