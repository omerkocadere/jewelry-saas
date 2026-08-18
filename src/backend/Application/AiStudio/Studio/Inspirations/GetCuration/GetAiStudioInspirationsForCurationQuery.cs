using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.GetCuration;

/// <summary>
/// The SuperAdmin curation list: every inspiration including de-listed ones, with the provenance a curator needs.
/// Newest first — a curator's working order is "what did I just add", not "what is popular".
///
/// <para>Deliberately NOT <see cref="ITenantScoped"/> and deliberately a separate query from
/// <see cref="Get.GetAiStudioInspirationsQuery"/> rather than a flag on it. Two queries means two DTOs, and two
/// DTOs is what makes the isolation rule structural: the tenant-facing type simply has no source field to leak
/// through. Reachable only from the SuperAdmin endpoint sub-group.</para>
/// </summary>
public sealed record GetAiStudioInspirationsForCurationQuery
    : QueryParamsBase,
        IQuery<PaginatedList<AiStudioInspirationAdminDto>>
{
    /// <summary>Filter by listing state. Null = both listed and de-listed.</summary>
    public bool? IsActive { get; init; }
}

internal sealed class GetAiStudioInspirationsForCurationQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ILocalizer localizer
) : IQueryHandler<GetAiStudioInspirationsForCurationQuery, PaginatedList<AiStudioInspirationAdminDto>>
{
    public async Task<Result<PaginatedList<AiStudioInspirationAdminDto>>> Handle(
        GetAiStudioInspirationsForCurationQuery request,
        CancellationToken cancellationToken
    )
    {
        var paged = await dbContext
            .AiStudioInspirations.AsNoTracking()
            .WhereIf(request.IsActive, i => i.IsActive == request.IsActive!.Value)
            .OrderBy(request.OrderBy ?? "Created desc")
            .Select(i => new AiStudioInspirationAdminDto
            {
                Id = i.Id,
                Url = i.AssetKey,
                SourceUrl = i.SourceAssetKey,
                Title = i.Title,
                Note = i.Note,
                DirectionName = i.CreativeDirectionKey,
                UseCount = i.UseCount,
                IsActive = i.IsActive,
                SourceAssetId = i.SourceAssetId,
                // Correlated subquery — SourceTenantId is a plain scalar with no FK by design, so there is no
                // navigation to project through. A soft-deleted tenant yields null and the screen shows a dash.
                SourceTenantName = dbContext
                    .Tenants.Where(t => t.Id == i.SourceTenantId)
                    .Select(t => t.Name)
                    .FirstOrDefault(),
            })
            .PageByAsync(request);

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
