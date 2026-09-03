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
        var movements = await MovementsAsync(vaultIds, ledger.Keys, anchors, cancellationToken);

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

                    var replayed = VaultPositionMath.Replay(
                        opening,
                        byAsset[asset].Where(entry => anchor is null || entry.OccurredAt > anchor.EffectiveAt)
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
    /// Bounded by the oldest anchor when every valuable the shop holds has one, and unbounded when any
    /// does not — that valuable has to be replayed from its first movement, and a query per valuable
    /// would cost more than reading some extra rows once. Narrowed per valuable afterwards.
    /// </remarks>
    private async Task<List<MovementRow>> MovementsAsync(
        List<int> vaultIds,
        IEnumerable<ValuableRef> held,
        Dictionary<ValuableRef, VaultCostBasis> anchors,
        CancellationToken cancellationToken
    )
    {
        var query = context.VaultMovements.AsNoTracking().Where(m => vaultIds.Contains(m.VaultId));

        if (anchors.Count > 0 && held.All(anchors.ContainsKey))
        {
            var from = anchors.Values.Min(a => a.EffectiveAt);
            query = query.Where(m => m.OccurredAt > from);
        }

        var rows = await query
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
