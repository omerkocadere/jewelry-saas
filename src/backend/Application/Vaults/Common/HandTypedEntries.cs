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
/// stays on the reversal line's actor and audit stamps. This was the tenant's ruling (2026-09-26).</para>
///
/// <para><b>Unless a count has closed over it — then at the undo.</b> A closed <see cref="VaultCount"/>
/// recorded how far the drawer was from its book at that moment, and the typo was in that book: the
/// difference it found is the mistake, already on record, and possibly already put right by hand as the
/// count asks. An undo slipped in before the count would rewrite the book the count was measured against,
/// so the recorded difference no longer reconciles with anything — and a correction booked from it would
/// be applied twice. So once a count has closed at or after the entry's date, the undo is dated when it
/// is done and lands after the count, like a fiş's. The accounting rule for a closed period: a reversal may
/// take the original's date only while that period is still open.</para>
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

    /// <summary>
    /// The opposite of every line of <paramref name="entry"/>, built but not yet posted, and dated as the
    /// class remarks say.
    /// </summary>
    /// <param name="reason">Why it was taken back, shown on the reversal lines; <c>null</c> for none.</param>
    /// <param name="now">When the undo is done — its date once a count has closed over the entry.</param>
    /// <remarks>
    /// Materialised before anything is posted: each reversal joins the entry's own
    /// <see cref="VaultTransaction.Movements"/> as it is added, and enumerating that collection while it
    /// grows would reverse the reversals.
    /// </remarks>
    public static async Task<List<VaultMovement>> ReversalsAsync(
        IApplicationDbContext context,
        VaultTransaction entry,
        ICurrentUser user,
        string? reason,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        // A count closed at the entry's very moment settles the tie as counted: which of the two came
        // first is unknowable, and an undo dated now is right either way, where one dated back is wrong
        // whenever the count saw the entry.
        var counted = await context.VaultCounts.AnyAsync(
            c => c.VaultId == entry.VaultId && c.Status == VaultCountStatus.Closed && c.ClosedAt >= entry.OccurredAt,
            cancellationToken
        );

        return
        [
            .. entry.Movements.Select(line =>
                line.Reverse(
                    new VaultMovementContext(counted ? now : line.OccurredAt, user.UserId, user.FullName, reason)
                )
            ),
        ];
    }
}
