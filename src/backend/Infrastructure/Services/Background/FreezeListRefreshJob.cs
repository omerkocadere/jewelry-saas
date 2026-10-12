using Hangfire;
using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>Every half hour: ask MASAK for the list, then screen the open accounts against any version not yet screened.</summary>
/// <remarks>The counter refreshes on its own before each sale; this keeps the list moving when nobody sells and catches
/// the cards that never come in. One run at a time; a failed run waits for the next tick rather than retrying.</remarks>
[AutomaticRetry(Attempts = 0)]
[DisableConcurrentExecution(timeoutInSeconds: 10 * 60)]
public sealed class FreezeListRefreshJob(FreezeListRefresher refresher, OpenRelationshipRescan rescan)
{
    public const string RecurringJobId = "freeze-list-refresh";

    public const string Schedule = "*/30 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await refresher.EnsureFreshAsync(TimeSpan.Zero, cancellationToken);
        await rescan.CatchUpAsync(cancellationToken);
    }
}
