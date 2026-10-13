using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Application.Compliance.Platform.GetFreezeListOverview;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Compliance.Platform.RefreshPlatformFreezeList;

/// <summary>The platform screen's "update the list now": under the same <see cref="FreezeListOptions.FreshFor"/> window
/// as everyone else, then the overview as it stands.</summary>
public sealed record RefreshPlatformFreezeListCommand : ICommand<FreezeListOverviewDto>;

internal sealed class RefreshPlatformFreezeListCommandHandler(
    FreezeListRefresher refresher,
    IApplicationDbContext context,
    IOptions<FreezeListOptions> options
) : ICommandHandler<RefreshPlatformFreezeListCommand, FreezeListOverviewDto>
{
    public async Task<Result<FreezeListOverviewDto>> Handle(
        RefreshPlatformFreezeListCommand request,
        CancellationToken cancellationToken
    )
    {
        await refresher.EnsureFreshAsync(options.Value.FreshFor, cancellationToken);
        return await FreezeListOverviews.ReadAsync(context, cancellationToken);
    }
}
