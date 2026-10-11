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

    /// <summary>
    /// Takes <paramref name="originals"/> back off their accounts: for each, the entry that undoes it
    /// (<see cref="CurrentAccountEntry.Reverse"/>), posted like any other.
    /// </summary>
    /// <param name="originals">
    /// The entries a cancelled document wrote, already narrowed to the ones the caller means — a fiş
    /// leaves out the corrections it was given since. None is nothing to do.
    /// </param>
    /// <param name="at">When the document is taken back.</param>
    /// <param name="description">What each statement line says: the reason given, or the document's number.</param>
    /// <returns>
    /// <see cref="CurrentAccountErrors.ReversalOntoClosedAccount"/> when an account the document posted to
    /// is closed or its card was deleted; nothing is applied then, and the caller's transaction rolls back.
    /// </returns>
    /// <remarks>
    /// <para>The ledger's half of a cancellation, as <c>VaultPosting.ReverseAsync</c> is the drawers':
    /// one copy, so a fiş and a stock purchase cannot come off an account in two different ways.</para>
    ///
    /// <para><b>A closed account takes no reversal either.</b> A card is deleted only at a zero balance,
    /// and the delete closes its account (<c>DeleteCounterpartyCommand</c>). Reversing an old document
    /// onto it afterwards would leave a balance on a card no screen can open — the debt the delete guard
    /// exists to prevent, and a row the balance list drops while its totals still count it. The card is
    /// asked as well as the flag, because a card deleted before the delete closed accounts left its
    /// account open.</para>
    ///
    /// <para><b>An entry of nothing has nothing to undo.</b> Before amounts were rounded on the way in,
    /// an entry under half a kuruş was accepted and stored as 0,00 — and no reversal of 0,00 can be
    /// built, so such a fiş could never be cancelled.</para>
    ///
    /// <para><b>The balances are read first, tracked and in one query</b>, so the <c>Local</c> lookup in
    /// <see cref="ApplyAsync"/> hits for every reversal. Left out, each one costs its own round trip
    /// while the transaction holds.</para>
    /// </remarks>
    public static async Task<Result> ReverseAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<CurrentAccountEntry> originals,
        DateTimeOffset at,
        ICurrentUser user,
        string? description,
        CancellationToken cancellationToken
    )
    {
        var reversible = originals.Where(e => e.Amount != 0).ToList();
        if (reversible.Count == 0)
            return Result.Success();

        var accountIds = reversible.Select(e => e.CurrentAccountId).Distinct().ToList();

        var open = await context.CurrentAccounts.CountAsync(
            a =>
                accountIds.Contains(a.Id)
                && a.IsActive
                && context.Counterparties.Any(c => c.Id == a.CounterpartyId),
            cancellationToken
        );
        if (open != accountIds.Count)
            return Result.Failure(CurrentAccountErrors.ReversalOntoClosedAccount);

        await context
            .CurrentAccountBalances.Where(b => accountIds.Contains(b.CurrentAccountId))
            .LoadAsync(cancellationToken);

        foreach (var original in reversible)
            await ApplyAsync(context, original.Reverse(at, user.UserId, user.FullName, description), cancellationToken);

        return Result.Success();
    }
}
