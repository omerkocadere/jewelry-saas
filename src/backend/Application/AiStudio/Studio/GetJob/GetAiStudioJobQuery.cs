using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.GetJob;

/// <summary>
/// Returns a render job's progress (status, failure reason, and asset URLs once completed). Tenant-scoped:
/// the global tenant filter restricts the lookup to the caller's tenant. Not cached — status changes
/// outside the command pipeline while the processor runs, so a live read avoids stale values.
/// </summary>
public sealed record GetAiStudioJobQuery(int Id) : IQuery<AiStudioJobDto>, ITenantScoped;

internal sealed class GetAiStudioJobQueryHandler(IApplicationDbContext dbContext, IAiStudioAssetService assets)
    : IQueryHandler<GetAiStudioJobQuery, AiStudioJobDto>
{
    public async Task<Result<AiStudioJobDto>> Handle(GetAiStudioJobQuery request, CancellationToken cancellationToken)
    {
        // Project directly to DTO in SQL — AssetKey temporarily fills Url; CloudFront signing is
        // not SQL-translatable and runs in memory via the `with` expression below.
        var dto = await dbContext
            .AiStudioJobs.AsNoTracking()
            .Where(j => j.Id == request.Id) // tenant filter applied globally
            .Select(j => new AiStudioJobDto
            {
                Status = j.Status,
                FailureReason = j.FailureReason,
                VariationCount = j.VariationCount,
                Assets = j
                    .Assets.OrderBy(a => a.VariationNumber)
                    .Select(a => new AiStudioAssetDto
                    {
                        Id = a.Id,
                        VariationNumber = a.VariationNumber,
                        Channel = a.Channel,
                        Role = a.Role,
                        Url = a.AssetKey,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<AiStudioJobDto>(AiStudioErrors.NotFound(request.Id));

        return dto with
        {
            Assets = [.. dto.Assets.Select(a => a with { Url = assets.GetAssetUrl(a.Url) })],
        };
    }
}
