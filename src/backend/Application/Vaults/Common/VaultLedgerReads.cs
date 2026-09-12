using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The two reads a position is built from: what the drawers hold, and what was last anchored.
/// </summary>
/// <remarks>
/// <para><b>Takes the already-scoped sets rather than the context</b>, for the reason
/// <see cref="VaultPositionSeeder.Unsettled"/> gives: the live read runs under the global tenant
/// filter, the seeder runs with no tenant context and passes the id explicitly. That is the only
/// difference between them, so it is the only thing the callers supply.</para>
///
/// <para>Written once because a seeded tenant and a tenant that kept its rows all along have to end
/// up with the same figures — which holds only while both spellings of "sum the drawers" and "the
/// newest anchor per valuable" stay identical. They had been two copies, and the anchor's tie-break
/// (<c>EffectiveAt</c>, then <c>Id</c>) is exactly the kind of rule that drifts silently.</para>
/// </remarks>
internal static class VaultLedgerReads
{
    /// <summary>The drawer rows themselves, projected — see <see cref="VaultBalanceRow"/>.</summary>
    public static async Task<List<VaultBalanceRow>> RowsAsync(
        IQueryable<VaultBalance> balances,
        CancellationToken cancellationToken
    )
    {
        var rows = await balances
            .Select(b => new
            {
                b.VaultId,
                b.Kind,
                b.Currency,
                b.Purity,
                b.GoldCoinId,
                b.Quantity,
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new VaultBalanceRow(
                r.VaultId,
                ValuableRef.From(r.Kind, r.Currency, r.Purity, r.GoldCoinId),
                r.Quantity
            )),
        ];
    }

    /// <summary>
    /// What the shop holds of every valuable: the drawers, plus what is between them.
    /// </summary>
    /// <remarks>
    /// <para><b>The one answer to "what does the shop hold", asked by the reader and by the writer.</b>
    /// A pending transfer left its source drawer and has reached no other, so it is in nobody's
    /// balances and is still the shop's. <see cref="VaultPositionMath.Apply"/> skips both transfer
    /// legs, so the position still counts it — and a position checked against the drawers alone
    /// disagrees with itself for as long as somebody is walking between two counters.</para>
    ///
    /// <para>That mattered on both sides and was written on one. The reader added the envelope back
    /// and the writer did not, so while any transfer was pending <c>CarryingUnitCost</c> refused every
    /// line of that valuable: fişler booked no profit and a count sheet with a surplus could not be
    /// closed at all. One body, so the two cannot answer differently again.</para>
    /// </remarks>
    public static async Task<Dictionary<ValuableRef, decimal>> HeldAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken
    )
    {
        var ledger = await LedgerAsync(context.VaultBalances.AsNoTracking(), cancellationToken);

        // Every drawer: cost belongs to the shop, so a transfer between two of its own counters is not
        // trade and neither end may be left out.
        foreach (var row in await InTransitTransfers.ReadAsync(context, sourceVaults: null, cancellationToken))
            ledger[row.Asset] = ledger.GetValueOrDefault(row.Asset) + row.Quantity;

        return ledger;
    }

    /// <summary>What the drawers actually hold, summed across them — the ledger's own answer.</summary>
    /// <remarks>
    /// Closed drawers included: a drawer is closed rather than emptied, and what it still holds is
    /// still the shop's.
    /// </remarks>
    public static async Task<Dictionary<ValuableRef, decimal>> LedgerAsync(
        IQueryable<VaultBalance> balances,
        CancellationToken cancellationToken
    )
    {
        var rows = await balances
            .Where(b => b.Quantity != 0m)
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
    /// The newest anchor per valuable.
    /// </summary>
    /// <remarks>
    /// Picked in memory: the table holds a handful of rows per tenant, one per period close.
    /// </remarks>
    public static async Task<Dictionary<ValuableRef, VaultCostBasis>> LatestAnchorsAsync(
        IQueryable<VaultCostBasis> anchors,
        CancellationToken cancellationToken
    )
    {
        var rows = await anchors.ToListAsync(cancellationToken);

        return rows.GroupBy(a => a.Asset)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(a => a.EffectiveAt).ThenByDescending(a => a.Id).First()
            );
    }
}

/// <summary>One drawer row, projected to the columns a fold actually reads.</summary>
/// <remarks>
/// <para><b>Not the entity.</b> A <see cref="VaultBalance"/> carries its audit stamps, its row
/// version and its tenant id, and a fold reads none of them — on a screen that is deliberately
/// uncached, sending them is paid on every open.</para>
///
/// <para><see cref="ValuableRef"/> is built after materialisation because
/// <see cref="VaultBalance.Asset"/> is a switch over four columns, translatable only as a CASE chain
/// nobody would keep in step with it. Same split, same reason, as <c>GetVaultMovementsQuery</c>.</para>
/// </remarks>
public readonly record struct VaultBalanceRow(int VaultId, ValuableRef Asset, decimal Quantity);
