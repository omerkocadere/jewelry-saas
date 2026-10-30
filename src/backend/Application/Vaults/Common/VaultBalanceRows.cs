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
    /// <para><b><c>FORCESEEK</c>, on the unique valuable index, is what keeps that to one drawer.</b>
    /// While the table is small — a young tenant, or every tenant on a young server — the optimizer
    /// prefers to scan it, and a scan under <c>HOLDLOCK</c> range-locks every row it passes: every other
    /// drawer, in every tenant, would wait for this close. Forced to seek
    /// <c>IX_VaultBalances_VaultId_Kind_Currency_Purity_GoldCoinId</c> on <c>VaultId</c> — the index
    /// <c>VaultBalanceConfiguration</c> declares through <c>HasUniqueValuablePerParent</c>, and the only
    /// one that leads with the drawer — it locks this drawer's keys and the range around them. Named
    /// rather than left to the optimizer, because the tenant filter composed on top offers the
    /// <c>TenantId</c> index too, and a seek there would hold the whole tenant. Renaming or dropping that
    /// index fails this query outright (error 8622 or an unknown-index error) rather than letting it
    /// quietly lock more.</para>
    ///
    /// <para>Composable, so the tenant filter still applies on top of it. Only meaningful inside a
    /// transaction: outside one the lock ends with the statement.</para>
    /// </remarks>
    public static IQueryable<VaultBalance> HeldFor(IApplicationDbContext context, int vaultId) =>
        context.VaultBalances.FromSql(
            $"""
            SELECT * FROM [VaultBalances] WITH (
                UPDLOCK,
                HOLDLOCK,
                FORCESEEK ([IX_VaultBalances_VaultId_Kind_Currency_Purity_GoldCoinId] ([VaultId]))
            )
            WHERE [VaultId] = {vaultId}
            """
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
/// nobody would keep in step with it. Same split, same reason, as <c>MovementLegProjection</c>.</para>
/// </remarks>
public readonly record struct VaultBalanceRow(int VaultId, ValuableRef Asset, decimal Quantity);
