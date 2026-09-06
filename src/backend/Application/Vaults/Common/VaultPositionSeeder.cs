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

        var seeded = 0;

        foreach (var tenantId in tenantIds)
        {
            var alreadyKeeping = await context
                .VaultAssetPositions.IgnoreQueryFilters()
                .AnyAsync(p => p.TenantId == tenantId, cancellationToken);

            if (alreadyKeeping)
                continue;

            seeded += await SeedTenantAsync(tenantId, cancellationToken);
        }

        if (seeded > 0)
            LogSeeded(seeded, tenantIds.Count);
    }

    /// <returns>How many positions were written.</returns>
    private async Task<int> SeedTenantAsync(int tenantId, CancellationToken cancellationToken)
    {
        var ledger = await LedgerAsync(tenantId, cancellationToken);
        var anchors = await AnchorsAsync(tenantId, cancellationToken);
        var movements = await MovementsAsync(tenantId, cancellationToken);

        var byAsset = movements.ToLookup(m => m.Asset, m => m.Entry);

        // Anchored valuables the drawers no longer hold still get a row: a cost the shop declared is
        // part of its history, and a missing row would read as "never held" rather than "emptied".
        foreach (var asset in ledger.Keys.Union(anchors.Keys))
        {
            var anchor = anchors.GetValueOrDefault(asset);

            var opening = anchor is null
                ? VaultPosition.Empty
                : new VaultPosition(anchor.Quantity, anchor.PureGoldCost, 0);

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

        return ledger.Keys.Union(anchors.Keys).Count();
    }

    private async Task<Dictionary<ValuableRef, decimal>> LedgerAsync(int tenantId, CancellationToken cancellationToken)
    {
        var rows = await context
            .VaultBalances.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(b => b.TenantId == tenantId && b.Quantity != 0m)
            .GroupBy(b => new
            {
                b.Kind,
                b.Currency,
                b.Purity,
                b.GoldCoinId,
            })
            .Select(g => new
            {
                g.Key.Kind,
                g.Key.Currency,
                g.Key.Purity,
                g.Key.GoldCoinId,
                Quantity = g.Sum(b => b.Quantity),
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => ValuableRef.From(r.Kind, r.Currency, r.Purity, r.GoldCoinId), r => r.Quantity);
    }

    private async Task<Dictionary<ValuableRef, VaultCostBasis>> AnchorsAsync(
        int tenantId,
        CancellationToken cancellationToken
    )
    {
        var anchors = await context
            .VaultCostBases.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        return anchors
            .GroupBy(a => a.Asset)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(a => a.EffectiveAt).ThenByDescending(a => a.Id).First()
            );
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
                m.SourceId,
                m.Quantity,
                m.CostBasisPureGold,
                m.PureGoldValue,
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
                    new PositionEntry(
                        m.Id,
                        m.OccurredAt,
                        m.MovementType,
                        m.SourceKind,
                        m.SourceId,
                        m.Quantity,
                        m.CostBasisPureGold,
                        m.PureGoldValue
                    )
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
