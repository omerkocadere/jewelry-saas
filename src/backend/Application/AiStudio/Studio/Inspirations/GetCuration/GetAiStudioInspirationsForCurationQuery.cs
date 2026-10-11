using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.GetCuration;

/// <summary>
/// The SuperAdmin curation list: every inspiration including de-listed ones, with the provenance a curator needs.
/// In the curator's own gallery order — the screen where positions are assigned has to be the screen that shows
/// them, or "move this to 2" is typed against a list the number does not describe. It also opens on the newest
/// work anyway, since promotion writes new rows at position 1.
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
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("sortOrder", "title", "useCount", "id");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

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
            // Id trails SortOrder so the page boundary stays stable even in the instant between a reorder's two
            // writes, when two rows can briefly share a position.
            .OrderBy(request.OrderBy ?? "sortOrder, id", GetAiStudioInspirationsForCurationQuery.Sorts)
            .Select(i => new AiStudioInspirationAdminDto
            {
                Id = i.Id,
                Url = i.AssetKey,
                SourceUrl = i.SourceAssetKey,
                Title = i.Title,
                Note = i.Note,
                // Carries the whole RecipeJson out of SQL and the one editable field out of here — the same
                // key-in, value-out shape Url and SourceUrl use below. Parsing is not SQL-translatable, and
                // JSON_VALUE would tie the query to a provider to save an in-memory parse of one page.
                UserDirection = i.RecipeJson,
                DirectionName = i.CreativeDirectionKey,
                UseCount = i.UseCount,
                SortOrder = i.SortOrder,
                IsActive = i.IsActive,
                SourceAssetId = i.SourceAssetId,
                // Correlated subquery — SourceTenantId is a plain scalar with no FK by design, so there is no
                // navigation to project through. A soft-deleted tenant yields null and the screen shows a dash.
                SourceTenantName = dbContext
                    .Tenants.Where(t => t.Id == i.SourceTenantId)
                    .Select(t => t.Name)
                    .FirstOrDefault(),
            })
            .PageByAsync(request, cancellationToken);

        return paged.Map(item =>
            item with
            {
                Url = assets.GetAssetUrl(item.Url),
                SourceUrl = assets.GetAssetUrlOrNull(item.SourceUrl),
                DirectionName = localizer.DirectionDisplayName(item.DirectionName),
                // Null for an unreadable recipe, which is the honest answer: the screen shows an empty field
                // rather than raw JSON, and saving over it leaves the stored recipe untouched (see the update
                // handler) instead of replacing it with a one-field rewrite.
                UserDirection = RenderRecipe.FromJson(item.UserDirection)?.UserDirection,
            }
        );
    }
}
