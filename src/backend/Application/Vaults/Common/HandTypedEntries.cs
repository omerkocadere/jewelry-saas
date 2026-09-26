using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Taking back a movement typed in by hand — the one kind of drawer transaction with no document behind
/// it to cancel instead.
/// </summary>
/// <remarks>
/// <para><b>Reversed, never edited or deleted.</b> The drawer's ledger only grows (see
/// <see cref="VaultMovement"/>): every line of the entry gets its opposite
/// <see cref="VaultMovementType.Reversal"/> inside the entry's own transaction, so the history keeps the
/// mistake, shows it cancelled, and can still rebuild the drawer for any moment.</para>
///
/// <para><b>Dated at the entry, not at the undo — unlike a cancelled fiş.</b> A fiş that is cancelled
/// was a sale that happened and was taken back later, and both events are real. A hand-typed entry that
/// is taken back is a typing mistake: "₺5.000 masraf" that was really ₺500 never left the drawer. Dated
/// at the entry's own time, the reversal makes every moment of the drawer's past read as it really was
/// — yesterday's expenses without the ₺5.000, and no ₺5.000 coming back today. Who took it back and when
/// stays on the reversal line's actor and audit stamps. This was the shop's ruling (2026-09-26).</para>
///
/// <para>One copy for both callers — a plain cancel, and an entry recorded in place of the wrong one —
/// so "which transactions may be taken back" has one answer.</para>
/// </remarks>
internal static class HandTypedEntries
{
    /// <summary>
    /// The hand-typed entry <paramref name="transactionId"/> on <paramref name="vaultId"/>, tracked with
    /// its lines, or why it cannot be taken back.
    /// </summary>
    /// <remarks>
    /// The caller has already asked <see cref="VaultAccess.FindWritableAsync"/> about this drawer, so the
    /// drawer is part of the lookup: an id from another drawer reads as not found here rather than being
    /// reversed on a drawer nobody checked.
    /// </remarks>
    public static async Task<Result<VaultTransaction>> FindCancellableAsync(
        IApplicationDbContext context,
        int vaultId,
        int transactionId,
        CancellationToken cancellationToken
    )
    {
        var entry = await context
            .VaultTransactions.Include(t => t.Movements)
            .FirstOrDefaultAsync(t => t.Id == transactionId && t.VaultId == vaultId, cancellationToken);

        if (entry is null)
            return Result.Failure<VaultTransaction>(VaultErrors.TransactionNotFound(transactionId));

        if (entry.SourceKind != VaultSourceKind.Manual)
            return Result.Failure<VaultTransaction>(VaultErrors.NotHandTyped);

        if (IsCancelled(entry.Movements))
            return Result.Failure<VaultTransaction>(VaultErrors.TransactionAlreadyCancelled);

        return Result.Success(entry);
    }

    /// <summary>Whether a hand-typed entry's lines include its undo.</summary>
    /// <remarks>
    /// A hand-typed entry is written whole and taken back whole, so one reversal line means all of it
    /// went — which is also why the history can read the answer off the lines it already loads.
    /// </remarks>
    public static bool IsCancelled(IEnumerable<VaultMovement> lines) =>
        lines.Any(m => m.MovementType == VaultMovementType.Reversal);

    /// <summary>The opposite of every line of <paramref name="entry"/>, built but not yet posted.</summary>
    /// <param name="reason">Why it was taken back, shown on the reversal lines; <c>null</c> for none.</param>
    /// <remarks>
    /// Materialised before anything is posted: each reversal joins the entry's own
    /// <see cref="VaultTransaction.Movements"/> as it is added, and enumerating that collection while it
    /// grows would reverse the reversals.
    /// </remarks>
    public static List<VaultMovement> Reversals(VaultTransaction entry, ICurrentUser user, string? reason) =>
        [
            .. entry.Movements.Select(line =>
                line.Reverse(new VaultMovementContext(line.OccurredAt, user.UserId, user.FullName, reason))
            ),
        ];

    /// <summary>Posts <paramref name="movements"/>, everything arriving before anything leaving.</summary>
    /// <remarks>
    /// <para><b>The order is what lets a correction through.</b> Taking back a ₺500 withdrawal and
    /// recording the ₺5.000 one it should have been is ₺4.500 out of the drawer overall; posted
    /// withdrawal-first, a drawer holding ₺4.600 would refuse the ₺5.000 before the ₺500 came back.
    /// With every arrival applied first the balance only falls afterwards, so it never dips below where
    /// it ends — and a refusal means the drawer really cannot cover the net.</para>
    ///
    /// <para>Stable, so the lines of one entry keep the order they were typed in.</para>
    /// </remarks>
    public static async Task<Result> PostAsync(
        VaultPosting posting,
        IEnumerable<VaultMovement> movements,
        CancellationToken cancellationToken
    )
    {
        foreach (var movement in movements.OrderByDescending(m => m.Quantity > 0m))
        {
            var posted = await posting.ApplyAsync(movement, cancellationToken);
            if (posted.IsFailure)
                return posted;
        }

        return Result.Success();
    }
}
