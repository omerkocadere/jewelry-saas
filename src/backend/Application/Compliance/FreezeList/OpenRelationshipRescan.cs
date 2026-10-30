using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Screens, once per list version, every card a tenant has an open account with — in every tenant.</summary>
/// <remarks>
/// <para><b>Who.</b> A card with any non-zero balance, in any unit: the tenant owes them or they owe the tenant. 6415 md. 12/3
/// gives whoever has a claim on or a debt to a listed person 30 days from the Gazette to report it, and md. 13/1 forbids
/// handing them what is theirs. A card with a closed account is screened when it next comes in. The platform keeps no
/// custody (emanet) or undelivered work, so a balance is the whole of an "open relationship" here.</para>
/// <para><b>When.</b> Keyed by version, not by who noticed the change: the counter often sees a new list before the
/// daily job does, and a rescan tied to "this refresh changed something" would then never run.</para>
/// <para><b>One card's failure is that card's.</b> The rest are still screened; the version is marked done only when every
/// card was, so the next run screens them all again — the one that failed with them.</para>
/// <para><b>Whose rows.</b> Runs in the platform scope: the cards are listed across every tenant
/// (<c>AcrossTenants()</c>), and each one is screened in a scope of its own tenant
/// (<see cref="IDataScopeRunner.InTenantAsync(int, Func{IServiceProvider, Task})"/>), so the screening, its notice to
/// the owners and what it records read and write that tenant's rows alone.</para>
/// </remarks>
public sealed partial class OpenRelationshipRescan(
    IApplicationDbContext context,
    IDataScopeRunner scopes,
    ILogger<OpenRelationshipRescan> logger
)
{
    public async Task<int> CatchUpAsync(CancellationToken cancellationToken)
    {
        var currentVersionId = await FreezeListIndexCache.CurrentVersionIdAsync(context, cancellationToken);
        var rescannedVersionId = await context
            .FreezeListStatuses.Where(s => s.Id == FreezeListStatus.SingletonId)
            .Select(s => s.LastRescannedVersionId)
            .SingleAsync(cancellationToken);
        if (currentVersionId is null || rescannedVersionId == currentVersionId)
            return 0;

        var cards = await context
            .Counterparties.AcrossTenants()
            .Where(c => c.CurrentAccount!.Balances.Any(b => b.Balance != 0))
            .Select(c => new { c.TenantId, c.Id })
            .ToListAsync(cancellationToken);

        var failed = 0;
        foreach (var card in cards)
        {
            try
            {
                await scopes.InTenantAsync(
                    card.TenantId,
                    services =>
                        services
                            .GetRequiredService<IComplianceScreening>()
                            .ScreenAsync(card.Id, ScreeningTrigger.ListChanged, cancellationToken)
                );
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                failed++;
                LogCardFailed(logger, exception, card.TenantId, card.Id, currentVersionId.Value);
            }
        }

        if (failed > 0)
        {
            LogRescanIncomplete(logger, failed, cards.Count, currentVersionId.Value);
            return cards.Count - failed;
        }

        await context
            .FreezeListStatuses.Where(s => s.Id == FreezeListStatus.SingletonId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastRescannedVersionId, currentVersionId), cancellationToken);
        return cards.Count;
    }

    [LoggerMessage(
        LogLevel.Error,
        "Freeze list rescan could not screen card {CounterpartyId} of tenant {TenantId} against version {VersionId}"
    )]
    private static partial void LogCardFailed(
        ILogger logger,
        Exception exception,
        int tenantId,
        int counterpartyId,
        int versionId
    );

    [LoggerMessage(
        LogLevel.Error,
        "Freeze list rescan of version {VersionId} left {Failed} of {Total} cards unscreened; the next run screens them again"
    )]
    private static partial void LogRescanIncomplete(ILogger logger, int failed, int total, int versionId);
}
