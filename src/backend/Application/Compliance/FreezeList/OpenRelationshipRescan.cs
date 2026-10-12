using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Screens, once per list version, every card a shop has an open account with — in every shop.</summary>
/// <remarks>
/// <para><b>Who.</b> A card with any non-zero balance, in any unit: the shop owes them or they owe the shop. 6415 md. 12/3
/// gives whoever has a claim on or a debt to a listed person 30 days from the Gazette to report it, and md. 13/1 forbids
/// handing them what is theirs. A card with a closed account is screened when it next comes in. The platform keeps no
/// custody (emanet) or undelivered work, so a balance is the whole of an "open relationship" here.</para>
/// <para><b>When.</b> Keyed by version, not by who noticed the change: the counter often sees a new list before the
/// half-hourly job does, and a rescan tied to "this refresh changed something" would then never run.</para>
/// </remarks>
public sealed class OpenRelationshipRescan(IApplicationDbContext context, IComplianceScreening screening)
{
    public async Task<int> CatchUpAsync(CancellationToken cancellationToken)
    {
        var currentVersionId = await context
            .FreezeListVersions.OrderByDescending(v => v.Id)
            .Select(v => (int?)v.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var status = await context
            .FreezeListStatuses.AsNoTracking()
            .SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);
        if (currentVersionId is null || status.LastRescannedVersionId == currentVersionId)
            return 0;

        var cards = await context
            .Counterparties.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CurrentAccount!.Balances.Any(b => b.Balance != 0))
            .Select(c => new { c.TenantId, c.Id })
            .ToListAsync(cancellationToken);

        foreach (var card in cards)
        {
            context.ChangeTracker.Clear();
            await screening.ScreenAsync(card.TenantId, card.Id, ScreeningTrigger.ListChanged, cancellationToken);
        }

        await context
            .FreezeListStatuses.Where(s => s.Id == FreezeListStatus.SingletonId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastRescannedVersionId, currentVersionId), cancellationToken);
        return cards.Count;
    }
}
