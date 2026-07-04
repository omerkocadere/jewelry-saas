using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.GetAsset;

/// <summary>
/// Returns one library asset's display summary (signed URL + channel). Powers the iterate-edit page mode:
/// the <c>?editFrom=</c> entry must survive a hard refresh, so the client re-resolves the asset from its id
/// alone — thumbnail and edit cost (one variation on the asset's channel) both derive from this. Tenant-scoped
/// via the global filter. Not cached: the signed URL is time-limited by design.
/// </summary>
public sealed record GetAiStudioAssetQuery(int Id) : IQuery<AiStudioAssetDto>, ITenantScoped;

internal sealed class GetAiStudioAssetQueryHandler(IApplicationDbContext dbContext, IAiStudioAssetService assets)
    : IQueryHandler<GetAiStudioAssetQuery, AiStudioAssetDto>
{
    public async Task<Result<AiStudioAssetDto>> Handle(
        GetAiStudioAssetQuery request,
        CancellationToken cancellationToken
    )
    {
        // AssetKey temporarily fills Url; CloudFront signing is not SQL-translatable and runs in memory below.
        var dto = await dbContext
            .AiStudioAssets.AsNoTracking()
            .Where(a => a.Id == request.Id) // tenant filter applied globally
            .Select(a => new AiStudioAssetDto
            {
                Id = a.Id,
                VariationNumber = a.VariationNumber,
                Channel = a.Channel,
                Role = a.Role,
                Url = a.AssetKey,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<AiStudioAssetDto>(AiStudioErrors.AssetNotFound(request.Id));

        return dto with
        {
            Url = assets.GetAssetUrl(dto.Url),
        };
    }
}
