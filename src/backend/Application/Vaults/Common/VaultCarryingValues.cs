using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// What the named valuables are held at right now, so a fiş can measure a payout against it.
/// </summary>
/// <remarks>
/// <para><b>The narrow twin of <see cref="VaultPositionReader"/>.</b> That one answers for everything
/// the shop holds and is read by a screen; this one answers for the handful of valuables on one fiş
/// and is read inside a sale. Same anchor, same replay, same completeness rule — the arithmetic is
/// <c>VaultPositionMath</c>'s in both cases, so the fiş and the position screen can never quote two
/// different costs for the same metal.</para>
///
/// <para><b>Across every drawer.</b> Cost belongs to the shop, quantity to a çekmece; see
/// <see cref="VaultCostBasis"/> for why a per-drawer basis would book profit on carrying gold from
/// the depo to the counter.</para>
///
/// <para><b>A valuable the replay cannot account for in full is simply absent from the result.</b>
/// Not zero, not an entry holding null — the caller asks the dictionary and gets nothing, and a line
/// costed from nothing is left out of every profit figure and counted as uncosted. Zero would report
/// the metal as acquired for free.</para>
/// </remarks>
internal sealed class VaultCarryingValues(IApplicationDbContext context)
{
    /// <returns>
    /// Per-unit carrying cost in grams of fine gold, keyed by valuable. <b>Unrounded</b> — a lira is
    /// held at 0,0001398 has and three decimals would report it as free; the caller multiplies by a
    /// quantity and rounds the product.
    /// </returns>
    public async Task<IReadOnlyDictionary<ValuableRef, decimal>> ReadAsync(
        IReadOnlyCollection<ValuableRef> assets,
        CancellationToken cancellationToken
    )
    {
        var wanted = assets.Where(a => a.IsValid()).ToHashSet();

        if (wanted.Count == 0)
            return new Dictionary<ValuableRef, decimal>();

        // Narrowed in SQL by kind, then matched exactly in memory. `AssetKey` is computed rather than
        // stored — the unique index is over the four columns — so there is no single column to filter
        // on, and a four-way match against an in-memory list is not something EF can translate. Kind
        // is the discriminator that matters: the unbounded set here is a shop's cash movements, and no
        // narrower filter would exclude them anyway.
        var kinds = wanted.Select(a => a.Kind).Distinct().ToList();

        // Closed drawers included: a drawer is closed rather than emptied, and what it still holds is
        // still the shop's.
        var vaultIds = await context.Vaults.AsNoTracking().Select(v => v.Id).ToListAsync(cancellationToken);

        var ledger = await LedgerAsync(vaultIds, kinds, wanted, cancellationToken);
        var anchors = await AnchorsAsync(kinds, wanted, cancellationToken);
        var movements = await MovementsAsync(vaultIds, kinds, wanted, cancellationToken);

        var byAsset = movements.ToLookup(m => m.Asset, m => m.Entry);
        var result = new Dictionary<ValuableRef, decimal>();

        foreach (var asset in wanted)
        {
            var anchor = anchors.GetValueOrDefault(asset);

            var opening = anchor is null
                ? VaultPosition.Empty
                : new VaultPosition(anchor.Quantity, anchor.PureGoldCost, anchor.RealizedPureGold, 0);

            // Written after the anchor, in the ledger's own order — see
            // VaultCostBasis.SettledThroughMovementId for why this is not a date comparison.
            var replayed = VaultPositionMath.Replay(
                opening,
                byAsset[asset].Where(e => anchor is null || e.Id > anchor.SettledThroughMovementId)
            );

            if (VaultPositionMath.CarryingUnitCost(replayed, ledger.GetValueOrDefault(asset)) is { } unit)
                result[asset] = unit;
        }

        return result;
    }

    /// <summary>What the drawers hold of these valuables, summed across them.</summary>
    private async Task<Dictionary<ValuableRef, decimal>> LedgerAsync(
        List<int> vaultIds,
        List<ValuableKind> kinds,
        HashSet<ValuableRef> wanted,
        CancellationToken cancellationToken
    )
    {
        var rows = await context
            .VaultBalances.AsNoTracking()
            .Where(b => vaultIds.Contains(b.VaultId) && kinds.Contains(b.Kind))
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

        return rows.Select(r => new
            {
                Asset = ValuableRef.From(r.Kind, r.Currency, r.Purity, r.GoldCoinId),
                r.Quantity,
            })
            .Where(r => wanted.Contains(r.Asset))
            .ToDictionary(r => r.Asset, r => r.Quantity);
    }

    /// <summary>The newest anchor per valuable, picked in memory over a handful of rows.</summary>
    private async Task<Dictionary<ValuableRef, VaultCostBasis>> AnchorsAsync(
        List<ValuableKind> kinds,
        HashSet<ValuableRef> wanted,
        CancellationToken cancellationToken
    )
    {
        var anchors = await context
            .VaultCostBases.AsNoTracking()
            .Where(a => kinds.Contains(a.Kind))
            .ToListAsync(cancellationToken);

        return anchors
            .Where(a => wanted.Contains(a.Asset))
            .GroupBy(a => a.Asset)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(a => a.EffectiveAt).ThenByDescending(a => a.Id).First()
            );
    }

    /// <summary>Every movement of these valuables that no anchor has settled yet.</summary>
    /// <remarks>
    /// The anchor cut is <see cref="VaultPositionReader.Unsettled"/>'s, composed rather than rewritten:
    /// it compares column to column and so translates, and a second spelling of it here would be a
    /// second chance to get the cutoff wrong.
    /// </remarks>
    private async Task<List<AssetEntry>> MovementsAsync(
        List<int> vaultIds,
        List<ValuableKind> kinds,
        HashSet<ValuableRef> wanted,
        CancellationToken cancellationToken
    )
    {
        var rows = await VaultPositionReader
            .Unsettled(
                context
                    .VaultMovements.AsNoTracking()
                    .Where(m => vaultIds.Contains(m.VaultId) && kinds.Contains(m.Kind)),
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
            .. rows.Select(m => new AssetEntry(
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
                ))
                .Where(e => wanted.Contains(e.Asset)),
        ];
    }

    private sealed record AssetEntry(ValuableRef Asset, PositionEntry Entry);
}
