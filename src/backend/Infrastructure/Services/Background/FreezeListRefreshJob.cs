using Hangfire;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Compliance.FreezeList;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>Once a day: ask MASAK for the list, then screen the open accounts against any version not yet screened.</summary>
/// <remarks>
/// <para>The counter refreshes on its own before each sale; this catches the cards that never come in — a customer the
/// tenant owes or who owes the tenant, put on the list while away. 6415 md. 12/3 gives 30 days from the Gazette to
/// report that claim or debt, and the list changes once or twice a month, so a day is ample.</para>
/// <para>One run at a time; a failed run waits for the next day rather than retrying (the next sale asks MASAK anyway).</para>
/// <para><b>Whose rows.</b> The list is the platform's, so the run opens the platform scope; the rescan lists the open
/// accounts across every tenant and screens each card in its own tenant's scope
/// (<see cref="OpenRelationshipRescan"/>).</para>
/// </remarks>
[AutomaticRetry(Attempts = 0)]
[DisableConcurrentExecution(timeoutInSeconds: 10 * 60)]
public sealed class FreezeListRefreshJob(IDataScopeRunner scopes)
{
    public const string RecurringJobId = "freeze-list-refresh";

    /// <summary>00:00 UTC — 03:00 in Turkey, while the tenants are shut.</summary>
    public const string Schedule = "0 0 * * *";

    public Task RunAsync(CancellationToken cancellationToken) =>
        scopes.InPlatformAsync(async services =>
        {
            await services.GetRequiredService<FreezeListRefresher>().EnsureFreshAsync(TimeSpan.Zero, cancellationToken);
            await services.GetRequiredService<OpenRelationshipRescan>().CatchUpAsync(cancellationToken);
        });
}
