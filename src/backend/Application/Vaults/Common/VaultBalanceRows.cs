using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The drawer rows a fold reads, projected once for every screen that folds them.
/// </summary>
/// <remarks>
/// <see cref="RowsAsync"/> takes the already-scoped set rather than the context: which vaults a caller
/// may read is its own question — <c>VaultAccess.Accessible</c>, a bank-account list, a locked drawer —
/// and the projection is the same whichever answer it gave.
/// </remarks>
internal static class VaultBalanceRows
{
    /// <summary>
    /// One drawer's rows, held against every writer until the surrounding transaction commits.
    /// </summary>
    /// <remarks>
    /// <para><c>UPDLOCK</c> keeps a sale off these rows until the transaction ends: it waits, rather
    /// than landing between this read and whatever is decided from it. Readers are not held up — an
    /// update lock is compatible with a shared one — and the rows are not changed, so a writer that
    /// read them earlier still saves against the row version it saw. <c>HOLDLOCK</c> covers the range,
    /// so a valuable the drawer has never held cannot arrive in the gap either.</para>
    ///
    /// <para>Composable, so the tenant filter still applies on top of it. Only meaningful inside a
    /// transaction: outside one the lock ends with the statement.</para>
    /// </remarks>
    public static IQueryable<VaultBalance> HeldFor(IApplicationDbContext context, int vaultId) =>
        context.VaultBalances.FromSql(
            $"SELECT * FROM [VaultBalances] WITH (UPDLOCK, HOLDLOCK) WHERE [VaultId] = {vaultId}"
        );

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
