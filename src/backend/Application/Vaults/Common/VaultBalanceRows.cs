using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The drawer rows a fold reads, projected once for every screen that folds them.
/// </summary>
/// <remarks>
/// Takes the already-scoped set rather than the context: which vaults a caller may read is its own
/// question — <c>VaultAccess.Accessible</c>, a bank-account list — and the projection is the same
/// whichever answer it gave.
/// </remarks>
internal static class VaultBalanceRows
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
