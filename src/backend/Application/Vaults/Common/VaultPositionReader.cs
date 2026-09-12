using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// What every valuable is held at, read from the drawer's own live figures and checked against them.
/// </summary>
/// <remarks>
/// <para><b>It used to replay the whole ledger on every read.</b> That was the only way to answer
/// "what did this cost" while nothing recorded the answer — and it meant the cost was recomputed by
/// this reader, again by the command that resets it, and not at all by the fiş, which measured a
/// payout against the shop's own price list instead. Three answers to one question, which the jeweler
/// met as two different figures both labelled kâr. <see cref="VaultAssetPosition"/> is the row that
/// was missing; <c>VaultPosting</c> keeps it, and this reads it.</para>
///
/// <para><b>The position is checked against the balances, never trusted over them.</b>
/// <see cref="VaultBalance"/> is what a drawer holds and a count can prove; the position is derived
/// state. Where they disagree the row says so and every figure on it is withheld —
/// <c>VaultPositionRowDto.IsComplete</c> — because a plausible number nobody can check is worse than
/// none. <c>VaultPositionSeeder</c> is what rebuilds a position that has drifted.</para>
///
/// <para><b>Across every drawer.</b> Quantity lives in a çekmece; cost belongs to the shop. See
/// <see cref="VaultCostBasis"/> for why a per-drawer basis would book profit on carrying gold from the
/// depo to the counter.</para>
/// </remarks>
internal sealed class VaultPositionReader(IApplicationDbContext context)
{
    public async Task<IReadOnlyList<AssetPosition>> ReadAsync(CancellationToken cancellationToken)
    {
        var ledger = await VaultLedgerReads.HeldAsync(context, cancellationToken);

        var positions = await context.VaultAssetPositions.AsNoTracking().ToListAsync(cancellationToken);
        var anchors = await VaultLedgerReads.LatestAnchorsAsync(context.VaultCostBases.AsNoTracking(), cancellationToken);

        var byAsset = positions.ToDictionary(p => p.Asset, p => p.Snapshot);

        return
        [
            .. ledger
                .Keys.Union(byAsset.Keys)
                .OrderBy(asset => asset.Kind)
                .ThenBy(asset => asset.AssetKey)
                .Select(asset => new AssetPosition(
                    asset,
                    byAsset.GetValueOrDefault(asset),
                    ledger.GetValueOrDefault(asset),
                    anchors.GetValueOrDefault(asset)
                )),
        ];
    }

}

/// <summary>One valuable, as the drawers and the position each see it.</summary>
/// <param name="Held">
/// What the movements say the shop holds and what it cost — <see cref="VaultAssetPosition"/>. Default
/// for a valuable the drawers hold but the position has never recorded, which
/// <see cref="ReconcilesWithLedger"/> then reports rather than hides.
/// </param>
/// <param name="LedgerQuantity">
/// What the drawers hold. The authoritative figure — <paramref name="Held"/> is checked against it
/// rather than trusted over it, because a position that disagrees is a bug and not a correction.
/// </param>
/// <param name="Anchor">The last cost declared by hand, or <c>null</c> if none ever was.</param>
internal sealed record AssetPosition(
    ValuableRef Asset,
    VaultPosition Held,
    decimal LedgerQuantity,
    VaultCostBasis? Anchor
)
{
    /// <summary>Whether the position reproduces what the drawers hold, at the module's own precision.</summary>
    public bool ReconcilesWithLedger =>
        Math.Round(Held.Quantity, 3, MidpointRounding.AwayFromZero)
        == Math.Round(LedgerQuantity, 3, MidpointRounding.AwayFromZero);
}
