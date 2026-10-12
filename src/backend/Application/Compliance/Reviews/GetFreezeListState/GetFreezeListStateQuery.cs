using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListState;

public sealed record GetFreezeListStateQuery : IQuery<FreezeListStateDto>, ITenantScoped;

internal sealed class GetFreezeListStateQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetFreezeListStateQuery, FreezeListStateDto>
{
    public async Task<Result<FreezeListStateDto>> Handle(
        GetFreezeListStateQuery request,
        CancellationToken cancellationToken
    )
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<FreezeListStateDto>(refusal);

        var status = await context
            .FreezeListStatuses.AsNoTracking()
            .SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);
        return new FreezeListStateDto(status.LastConfirmedAt, status.ConsecutiveFailures > 0);
    }
}
