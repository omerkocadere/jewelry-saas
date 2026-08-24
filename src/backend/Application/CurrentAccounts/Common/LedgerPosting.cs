using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Application.CurrentAccounts.Common;

/// <summary>
/// Puts an entry onto a customer's account: finds or opens the balance row for its unit, applies it,
/// and queues both for the same <c>SaveChanges</c>.
/// </summary>
/// <remarks>
/// <para>The ledger's counterpart to <see cref="Vaults.Common.VaultPosting"/>, and it exists for the
/// same reason: an entry and the balance it moved are one fact, and it only takes one caller writing
/// the first half to leave a customer's debt disagreeing with the statement that explains it.</para>
///
/// <para><b>Already-tracked rows come first.</b> One fiş can post twice to the same account — a lira
/// residual and a metal one, or a sale and the collection taken against it in the same transaction —
/// and a second database lookup would hand back a fresh untracked row for a balance this unit of work
/// has already moved. EF would then insert a duplicate against the unique index, or keep only the
/// last entry's effect. <c>Local</c> is what keeps a multi-line document adding up.</para>
/// </remarks>
internal static class LedgerPosting
{
    public static async Task ApplyAsync(
        IApplicationDbContext context,
        CurrentAccountEntry entry,
        CancellationToken cancellationToken
    )
    {
        var balance =
            context.CurrentAccountBalances.Local.FirstOrDefault(b =>
                b.CurrentAccountId == entry.CurrentAccountId && b.Unit == entry.Unit
            )
            ?? await context.CurrentAccountBalances.FirstOrDefaultAsync(
                b => b.CurrentAccountId == entry.CurrentAccountId && b.Unit == entry.Unit,
                cancellationToken
            );

        if (balance is null)
        {
            balance = CurrentAccountBalance.Open(entry.CurrentAccountId, entry.Unit);
            context.CurrentAccountBalances.Add(balance);
        }

        balance.Post(entry);
        context.CurrentAccountEntries.Add(entry);
    }
}
