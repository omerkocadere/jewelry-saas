using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Replays what every valuable cost the shop, from its last declared anchor and the movements after it.
/// </summary>
/// <remarks>
/// <para>The one place the ledger is turned into a position. Two callers need it — the report that
/// shows the figures and the command that resets one of them — and a second implementation would be
/// free to disagree with the first about the very number it is about to overwrite.</para>
///
/// <para><b>Across every drawer.</b> Quantity lives in a drawer; cost belongs to the shop. See
/// <see cref="VaultCostBasis"/> for why a per-drawer basis would book profit on carrying gold from the
/// depo to the counter.</para>
/// </remarks>
internal sealed class VaultPositionReader(IApplicationDbContext context)
{
    public async Task<IReadOnlyList<AssetPosition>> ReadAsync(CancellationToken cancellationToken)
    {
        // Closed drawers included: a drawer is closed rather than emptied, and what it still holds is
        // still the shop's.
        var vaultIds = await context.Vaults.AsNoTracking().Select(v => v.Id).ToListAsync(cancellationToken);

        var ledger = await LedgerAsync(vaultIds, cancellationToken);
        await AddInTransitAsync(ledger, cancellationToken);
        var anchors = await LatestAnchorsAsync(cancellationToken);
        var movements = await MovementsAsync(vaultIds, cancellationToken);

        // Indexed once rather than rescanned per valuable. The replay below runs for every asset the
        // shop holds, and filtering the flat list inside it walked the whole ledger each time —
        // assets × movements record comparisons, which for a year of history and a couple of dozen
        // valuables is over a million. ValuableRef is a record, so it hashes.
        var byAsset = movements.ToLookup(m => m.Asset, m => m.Entry);

        return
        [
            .. ledger
                .Keys.Union(anchors.Keys)
                .OrderBy(asset => asset.Kind)
                .ThenBy(asset => asset.AssetKey)
                .Select(asset =>
                {
                    var anchor = anchors.GetValueOrDefault(asset);

                    var opening = anchor is null
                        ? VaultPosition.Empty
                        : new VaultPosition(anchor.Quantity, anchor.PureGoldCost, anchor.RealizedPureGold, 0);

                    // Written after the anchor, in the ledger's own order — see
                    // VaultCostBasis.SettledThroughMovementId for why this is not a date comparison.
                    var replayed = VaultPositionMath.Replay(
                        opening,
                        byAsset[asset].Where(entry => anchor is null || entry.Id > anchor.SettledThroughMovementId)
                    );

                    return new AssetPosition(asset, replayed, ledger.GetValueOrDefault(asset), anchor);
                }),
        ];
    }

    /// <summary>What the drawers actually hold, summed across them — the ledger's own answer.</summary>
    private async Task<Dictionary<ValuableRef, decimal>> LedgerAsync(
        List<int> vaultIds,
        CancellationToken cancellationToken
    )
    {
        var rows = await context
            .VaultBalances.AsNoTracking()
            .Where(b => vaultIds.Contains(b.VaultId) && b.Quantity != 0m)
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

        return rows.ToDictionary(
            row => ValuableRef.From(row.Kind, row.Currency, row.Purity, row.GoldCoinId),
            row => row.Quantity
        );
    }

    /// <summary>
    /// Adds what is between drawers to what is in them.
    /// </summary>
    /// <remarks>
    /// <para><b>A pending transfer is an envelope somebody is carrying</b> — it left the source the
    /// moment it was created and reaches the target only on acceptance, so it is in neither drawer's
    /// contents (see <see cref="VaultTransferStatus"/>). The shop still owns it.</para>
    ///
    /// <para>Leaving it out would contradict the rule this whole type is built on: cost is held per
    /// tenant precisely because moving metal between the shop's own drawers is not trade. It would also
    /// raise a false alarm — the replay skips both transfer legs, so a transfer in flight makes the
    /// replayed quantity disagree with the drawers' own, and every row would report itself
    /// untrustworthy for as long as somebody was walking between two counters.</para>
    /// </remarks>
    private async Task AddInTransitAsync(Dictionary<ValuableRef, decimal> ledger, CancellationToken cancellationToken)
    {
        // Every drawer: cost belongs to the shop, so a transfer between two of its own counters is not
        // trade and neither end may be left out.
        var rows = await InTransitTransfers.ReadAsync(context, sourceVaults: null, cancellationToken);

        foreach (var row in rows)
            ledger[row.Asset] = ledger.GetValueOrDefault(row.Asset) + row.Quantity;
    }

    /// <summary>
    /// The newest anchor per valuable.
    /// </summary>
    /// <remarks>
    /// Picked in memory: the table holds a handful of rows per tenant — one per period close — and
    /// asking SQL for a per-group newest means a correlated subquery per valuable to save a page read.
    /// </remarks>
    private async Task<Dictionary<ValuableRef, VaultCostBasis>> LatestAnchorsAsync(CancellationToken cancellationToken)
    {
        var anchors = await context.VaultCostBases.AsNoTracking().ToListAsync(cancellationToken);

        return anchors
            .GroupBy(a => a.Asset)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(a => a.EffectiveAt).ThenByDescending(a => a.Id).First()
            );
    }

    /// <summary>
    /// Every movement that could still matter, in one query.
    /// </summary>
    /// <remarks>
    /// <para><b>Each valuable is cut at its own anchor, in SQL.</b> The replay applies movements after
    /// the newest anchor for that valuable, so a movement no anchor sits at or after is exactly the
    /// set worth reading — which is what the <c>EXISTS</c> below asks. A valuable that has never been
    /// anchored matches nothing and keeps its whole history, which is what replaying from empty
    /// needs.</para>
    ///
    /// <para><b>It used to be all or nothing</b>, bounded only when every held valuable had an anchor
    /// — so the shipping default, a shop that has never declared a basis, read the tenant's entire
    /// movement table into memory on every position read, and one un-anchored valuable did the same to
    /// every other. The position is cached for five minutes and dropped by every fiş, so that was a
    /// full-table read after each sale, growing with the shop's history for as long as it trades.</para>
    /// </remarks>
    private async Task<List<MovementRow>> MovementsAsync(List<int> vaultIds, CancellationToken cancellationToken)
    {
        var rows = await Unsettled(
                context.VaultMovements.AsNoTracking().Where(m => vaultIds.Contains(m.VaultId)),
                context.VaultCostBases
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
            .. rows.Select(m => new MovementRow(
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
            )),
        ];
    }

    /// <summary>
    /// The movements no anchor has settled yet — each valuable cut at its own, in SQL.
    /// </summary>
    /// <remarks>
    /// Composed rather than written inline so a test can read the SQL it emits: the whole point of the
    /// clause is that the database applies it, and a shape EF could only evaluate in memory would
    /// quietly go back to reading the whole table. Takes the two sets rather than the context so that
    /// test needs nothing but a model.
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

    private sealed record MovementRow(ValuableRef Asset, PositionEntry Entry);
}

/// <summary>One valuable, as the ledger and the replay each see it.</summary>
/// <param name="LedgerQuantity">
/// What the drawers hold. The authoritative figure — <paramref name="Replayed"/> is checked against
/// it rather than trusted over it, because a replay that disagrees is a bug and not a correction.
/// </param>
/// <param name="Anchor">The declared cost this was replayed from, or <c>null</c> if none was ever set.</param>
internal sealed record AssetPosition(
    ValuableRef Asset,
    VaultPosition Replayed,
    decimal LedgerQuantity,
    VaultCostBasis? Anchor
)
{
    /// <summary>Whether the replay reproduced what the drawers hold, at the module's own precision.</summary>
    public bool ReconcilesWithLedger =>
        Math.Round(Replayed.Quantity, 3, MidpointRounding.AwayFromZero)
        == Math.Round(LedgerQuantity, 3, MidpointRounding.AwayFromZero);
}
