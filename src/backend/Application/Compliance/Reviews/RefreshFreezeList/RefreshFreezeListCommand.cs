using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Application.Compliance.Reviews.RefreshFreezeList;

/// <summary>The owner's "update the list now". Under the same <see cref="FreezeListOptions.FreshFor"/> window as the
/// counter, so it cannot be used to hammer MASAK: within it, the answer is the copy the last ask brought. The open accounts
/// are screened against a new version by the daily job.</summary>
public sealed record RefreshFreezeListCommand : ICommand<FreezeListStateDto>, ITenantScoped;

internal sealed class RefreshFreezeListCommandHandler(
    FreezeListRefresher refresher,
    IOptions<FreezeListOptions> options
) : ICommandHandler<RefreshFreezeListCommand, FreezeListStateDto>
{
    public async Task<Result<FreezeListStateDto>> Handle(
        RefreshFreezeListCommand request,
        CancellationToken cancellationToken
    )
    {
        var freshness = await refresher.EnsureFreshAsync(options.Value.FreshFor, cancellationToken);
        return new FreezeListStateDto(freshness.LastConfirmedAt, freshness.Stale);
    }
}
