using Hangfire;
using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>Once a day: ask MASAK for the list, then screen the open accounts against any version not yet screened.</summary>
/// <remarks>
/// <para>The counter refreshes on its own before each sale; this catches the cards that never come in — a customer the
/// shop owes or who owes the shop, put on the list while away. 6415 md. 12/3 gives 30 days from the Gazette to report
/// that claim or debt, and the list changes once or twice a month, so a day is ample.</para>
/// <para>One run at a time; a failed run waits for the next day rather than retrying (the next sale asks MASAK anyway).</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
[DisableConcurrentExecution(timeoutInSeconds: 10 * 60)]
public sealed class FreezeListRefreshJob(FreezeListRefresher refresher, OpenRelationshipRescan rescan)
{
    public const string RecurringJobId = "freeze-list-refresh";

    /// <summary>00:00 UTC — 03:00 in Turkey, while the shops are shut.</summary>
    public const string Schedule = "0 0 * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await refresher.EnsureFreshAsync(TimeSpan.Zero, cancellationToken);
        await rescan.CatchUpAsync(cancellationToken);
    }
}
