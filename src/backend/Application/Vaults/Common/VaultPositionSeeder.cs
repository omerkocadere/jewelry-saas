using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>Builds each tenant's live vault positions from its ledger, for tenants that have none.</summary>
public interface IVaultPositionSeeder
{
    Task SeedAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Gives a tenant that traded before <see cref="VaultAssetPosition"/> existed the rows it would have.
/// </summary>
/// <remarks>
/// <para><b>The position is derived state, so this invents nothing.</b> It replays the newest anchor
/// and the movements after it — the same <c>VaultPositionMath.Replay</c> the drawer folds a movement
/// at a time — and writes down what comes out. A tenant seeded here and a tenant that had been keeping
/// its rows all along end up with the same figures, because the rule is the same rule.</para>
///
/// <para><b>Idempotent, and skipped per tenant rather than per row.</b> A tenant with any position row
/// is left alone: from its first movement onwards <c>VaultPosting</c> keeps the rows itself, and
/// re-deriving them here would overwrite live figures from a replay that runs outside the drawer's own
/// ordering. All or nothing is the honest granularity — a half-seeded tenant is the state nobody could
/// reason about.</para>
///
/// <para><b>Runs once at startup, as a Hangfire job.</b> Not a <c>BackgroundService</c>, so several app
/// instances cannot each seed the same tenant; not a schema migration, because the rule it applies is
/// a weighted average that would have to be written a second time in SQL — and a second spelling of
/// this arithmetic is exactly what this whole design removes.</para>
///
/// <para>No tenant context: it bypasses the global filter and passes the id explicitly, the way every
/// background sweep in the app does.</para>
/// </remarks>
internal sealed partial class VaultPositionSeeder(IApplicationDbContext context, ILogger<VaultPositionSeeder> logger)
    : IVaultPositionSeeder
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var tenantIds = await context
            .VaultBalances.IgnoreQueryFilters()
            .AsNoTracking()
            .Select(b => b.TenantId)
            .Distinct()
            .ToListAsync(cancellationToken);

        // Which tenants are already keeping their own rows, in one read rather than one per tenant:
        // this runs on every boot, and all it usually learns is that there is nothing to do.
        var alreadyKeeping = await context
            .VaultAssetPositions.IgnoreQueryFilters()
            .AsNoTracking()
            .Select(p => p.TenantId)
            .Distinct()
            .ToHashSetAsync(cancellationToken);

        var seeded = 0;

        foreach (var tenantId in tenantIds.Where(id => !alreadyKeeping.Contains(id)))
            seeded += await SeedTenantAsync(tenantId, cancellationToken);

        if (seeded > 0)
            LogSeeded(seeded, tenantIds.Count);
    }

    /// <returns>How many positions were written.</returns>
    private async Task<int> SeedTenantAsync(int tenantId, CancellationToken cancellationToken)
    {
        var ledger = await VaultLedgerReads.LedgerAsync(
            context.VaultBalances.IgnoreQueryFilters().AsNoTracking().Where(b => b.TenantId == tenantId),
            cancellationToken
        );

        var anchors = await VaultLedgerReads.LatestAnchorsAsync(
            context.VaultCostBases.IgnoreQueryFilters().AsNoTracking().Where(a => a.TenantId == tenantId),
            cancellationToken
        );
        var movements = await MovementsAsync(tenantId, cancellationToken);

        var byAsset = movements.ToLookup(m => m.Asset, m => m.Entry);

        // Everything with a history, from all three sources, because each covers a gap the others
        // leave.
        //
        // The drawers answer for what is sitting in one right now. An anchored valuable the drawers no
        // longer hold still gets a row: a cost the shop declared is part of its history, and a missing
        // row would read as "never held" rather than "emptied".
        //
        // And the movements answer for metal that is in neither — a transfer in flight has left its
        // source and reached no target, so it is in nobody's balances and is still the shop's. Seeded
        // from the drawers alone, a tenant whose whole 22-ayar hurda was walking between two counters
        // at boot got no row for it at all, and never would: VaultPositionMath skips both transfer
        // legs, so the position stayed at zero while the drawer filled up, and CarryingUnitCost
        // refused that valuable for good. VaultLedgerReads.HeldAsync states the same rule for the
        // live read; this is it on the seeding side.
        var assets = ledger.Keys.Union(anchors.Keys).Union(byAsset.Select(g => g.Key)).ToList();

        foreach (var asset in assets)
        {
            var anchor = anchors.GetValueOrDefault(asset);

            var opening = anchor?.Settles ?? VaultPosition.Empty;

            // Written after the anchor, in the ledger's own order — see
            // VaultCostBasis.SettledThroughMovementId for why this is not a date comparison.
            var replayed = VaultPositionMath.Replay(
                opening,
                byAsset[asset].Where(e => anchor is null || e.Id > anchor.SettledThroughMovementId)
            );

            var position = VaultAssetPosition.Open(asset);
            position.Set(replayed);

            // Set by hand: the interceptor reads a tenant from the request, and there is none here.
            position.TenantId = tenantId;

            context.VaultAssetPositions.Add(position);
        }

        await context.SaveChangesAsync(cancellationToken);

        return assets.Count;
    }

    private async Task<List<(ValuableRef Asset, PositionEntry Entry)>> MovementsAsync(
        int tenantId,
        CancellationToken cancellationToken
    )
    {
        var rows = await Unsettled(
                context.VaultMovements.IgnoreQueryFilters().AsNoTracking().Where(m => m.TenantId == tenantId),
                context.VaultCostBases.IgnoreQueryFilters().Where(a => a.TenantId == tenantId)
            )
            .Select(m => new
            {
                m.Id,
                m.OccurredAt,
                m.MovementType,
                m.SourceKind,
                m.Quantity,
                m.CostBasisPureGold,
                m.Kind,
                m.Currency,
                m.Purity,
                m.GoldCoinId,
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(m =>
                (
                    ValuableRef.From(m.Kind, m.Currency, m.Purity, m.GoldCoinId),
                    new PositionEntry(m.Id, m.OccurredAt, m.MovementType, m.SourceKind, m.Quantity, m.CostBasisPureGold)
                )
            ),
        ];
    }

    /// <summary>
    /// The movements no anchor has settled yet — each valuable cut at its own, in SQL.
    /// </summary>
    /// <remarks>
    /// <para>Composed rather than written inline so a test can read the SQL it emits: the whole point
    /// of the clause is that the database applies it, and a shape EF could only evaluate in memory
    /// would quietly go back to reading the whole table. Takes the two sets rather than the context so
    /// that test needs nothing but a model.</para>
    ///
    /// <para>A valuable that has never been anchored matches nothing here and keeps its whole history,
    /// which is what replaying from empty needs.</para>
    /// </remarks>
    internal static IQueryable<VaultMovement> Unsettled(
        IQueryable<VaultMovement> movements,
        IQueryable<VaultCostBasis> anchors
    ) =>
        movements.Where(m =>
            !anchors.Any(a =>
                a.Kind == m.Kind
                && a.Currency == m.Currency
                && a.Purity == m.Purity
                && a.GoldCoinId == m.GoldCoinId
                && a.SettledThroughMovementId >= m.Id
            )
        );

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Seeded {PositionCount} vault positions across {TenantCount} tenant(s) from the ledger."
    )]
    private partial void LogSeeded(int positionCount, int tenantCount);
}
