using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Whether anything refers to a drawer — the one question "can it be deleted?" turns on.
/// </summary>
/// <remarks>
/// <para><b>One query for the delete and for the admin list's "Sil" flag.</b> The list reads it per row
/// and the delete reads it per vault, and a second copy of a list of eight tables is exactly the one
/// that would forget the ninth: the button would be offered and the delete would refuse, or the other
/// way round.</para>
///
/// <para><b>Everything that names a drawer, closed or not.</b> A movement, a transaction, a transfer
/// into or out of it, a count, a balance row, a fiş rung up at it, a stock purchase received into it
/// and a customer's entry settled through it. Each is a place the money went, and a drawer deleted from
/// under them is one nobody can open to answer "nereye gitti" — those are closed instead, which keeps
/// the lot. The balance row is in the list although a movement always comes with it: a row that
/// reached zero is kept, and a balance with no movement behind it would be money in the tenant's totals
/// with no drawer to stand in.</para>
///
/// <para><b>Not the staff.</b> An assignment is who may open the drawer, not where anything went; it
/// goes with the drawer. And not a card rate or a tender's settlement account — those name a bank
/// account, never a drawer.</para>
/// </remarks>
internal static class VaultHistory
{
    /// <summary>The vaults nothing refers to.</summary>
    /// <param name="context">
    /// Read inside the predicate, one <c>EXISTS</c> per table, so the answer stays one round trip whether
    /// it narrows a list or is asked of one vault.
    /// </param>
    public static IQueryable<Vault> WithoutHistory(this IQueryable<Vault> vaults, IApplicationDbContext context) =>
        vaults.Where(v =>
            !context.VaultMovements.Any(m => m.VaultId == v.Id)
            && !context.VaultTransactions.Any(t => t.VaultId == v.Id)
            // Each end asked on its own: the transfers are indexed by the drawer they left and by the
            // drawer they are for, and one EXISTS over "either" can be answered from neither.
            && !context.VaultTransfers.Any(t => t.SourceVaultId == v.Id)
            && !context.VaultTransfers.Any(t => t.TargetVaultId == v.Id)
            && !context.VaultCounts.Any(c => c.VaultId == v.Id)
            && !context.VaultBalances.Any(b => b.VaultId == v.Id)
            && !context.SaleDocuments.Any(d => d.VaultId == v.Id)
            && !context.StockPurchases.Any(p => p.VaultId == v.Id)
            && !context.CurrentAccountEntries.Any(e => e.VaultId == v.Id)
        );
}
