using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Compliance.Reviews.RefreshFreezeList;

/// <summary>The owner's "update the list now". Under the same one-minute window as the counter, so it cannot be used to
/// hammer MASAK; the open accounts are screened against a new version by the half-hourly job.</summary>
public sealed record RefreshFreezeListCommand : ICommand<FreezeListStateDto>, ITenantScoped;

internal sealed class RefreshFreezeListCommandHandler(
    FreezeListRefresher refresher,
    ICurrentUser currentUser,
    IOptions<FreezeListOptions> options
) : ICommandHandler<RefreshFreezeListCommand, FreezeListStateDto>
{
    public async Task<Result<FreezeListStateDto>> Handle(
        RefreshFreezeListCommand request,
        CancellationToken cancellationToken
    )
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<FreezeListStateDto>(refusal);

        var freshness = await refresher.EnsureFreshAsync(options.Value.FreshFor, cancellationToken);
        return new FreezeListStateDto(freshness.LastConfirmedAt, freshness.Stale);
    }
}
