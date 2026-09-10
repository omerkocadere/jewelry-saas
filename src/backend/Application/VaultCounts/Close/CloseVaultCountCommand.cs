using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Close;

/// <summary>
/// Settles a count sheet: every counted line that disagrees with the drawer gets an adjustment, and
/// the drawer ends up holding what was physically counted.
/// </summary>
/// <remarks>
/// <para>Writes <see cref="VaultMovementType.CountAdjustment"/> movements and nothing else. It never
/// sets a balance directly — a drawer whose quantity changed with no movement explaining it is exactly
/// what the ledger promises cannot happen, and a count is the operation most tempted to do it.</para>
///
/// <para>An <b>uncounted line is left alone.</b> A drawer carries thirty asset rows and a seller counts
/// the ten that matter; reading the other twenty as zero would write off the whole drawer on the
/// strength of what nobody looked at.</para>
/// </remarks>
public sealed record CloseVaultCountCommand(int CountId, string? Notes)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    // Writes vault movements, so the position replay behind them is now stale. It is the first
    // cached figure a drawer movement can invalidate — every other drawer figure is read live.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.VaultPosition];
}

internal sealed class CloseVaultCountCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    VaultPosting vaultPosting,
    TimeProvider timeProvider
) : ICommandHandler<CloseVaultCountCommand>
{
    public async Task<Result> Handle(CloseVaultCountCommand request, CancellationToken cancellationToken)
    {
        // Read once outside only to answer "may you, and is there anything to settle" — nothing loaded
        // here is mutated. Everything the write touches is loaded again inside the transaction.
        var check = await VaultCountAccess.FindOpenAsync(context, currentUser, request.CountId, cancellationToken);
        if (check.IsFailure)
            return Result.Failure(check.Error);

        if (!check.Value.Lines.Any(l => l.CountedQuantity is not null))
            return Result.Failure(VaultCountErrors.NothingCounted);

        return await context.ExecuteInTransactionAsync(ct => WriteAsync(request, ct), cancellationToken);
    }

    /// <remarks>
    /// <b>Everything is loaded in here, not before.</b> <c>ExecuteInTransactionAsync</c> clears the
    /// change tracker before each attempt, so an entity read outside is detached by the time this runs
    /// — and detachment is asymmetric: rows this method <c>Add</c>s still save, while every
    /// <i>mutation</i> writes nothing at all, silently. Here that would be a drawer full of adjustment
    /// movements behind balances that never moved, and a sheet still marked open.
    /// </remarks>
    private async Task<Result> WriteAsync(CloseVaultCountCommand request, CancellationToken cancellationToken)
    {
        var count = await context
            .VaultCounts.Include(c => c.Lines)
            .FirstOrDefaultAsync(c => c.Id == request.CountId, cancellationToken);

        if (count is null)
            return Result.Failure(VaultCountErrors.NotFound(request.CountId));

        var now = timeProvider.GetUtcNow();

        // Tracked, and deliberately so: VaultPosting finds these same instances in Local and applies the
        // movement to them. A second, untracked read would let EF insert a duplicate against the unique
        // index or apply only the last movement.
        var live = await context
            .VaultBalances.Where(b => b.VaultId == count.VaultId)
            .ToDictionaryAsync(b => b.Asset, cancellationToken);

        // The tenant's position rows go with them, and for the same reason: VaultPositions.ForAsync
        // reads Local first, so without this each distinct valuable on the sheet costs a seek of its
        // own — a twenty-five line count, twenty-five of them. One row per valuable per tenant, so
        // the whole set is a few dozen rows.
        await context.VaultAssetPositions.LoadAsync(cancellationToken);

        var movementContext = new VaultMovementContext(
            now,
            currentUser.UserId,
            currentUser.FullName,
            VaultSourceKind.VaultCount,
            count.Id,
            Description: request.Notes?.Trim() ?? count.Notes
        );

        foreach (var line in count.Lines)
        {
            var held = live.TryGetValue(line.Asset, out var balance) ? balance.Quantity : 0m;

            // Against the live balance, never against the line's frozen expected figure. A sale can
            // settle while the sheet is open, and adjusting by the difference the sheet showed would
            // undo that sale — the drawer would end up holding what it held before the customer walked
            // in. The point of a count is to leave it holding what was physically counted.
            var difference = count.Settle(line, held);

            if (difference is not { } delta)
                continue;

            var movement = VaultMovement.Create(
                count.VaultId,
                line.Asset,
                Math.Abs(delta),
                VaultMovementType.CountAdjustment,
                movementContext,
                delta > 0 ? VaultDirection.In : VaultDirection.Out
            );

            var posted = await vaultPosting.ApplyAsync(movement, MovementBasis.Market, cancellationToken);
            if (posted.IsFailure)
                return posted;
        }

        // Only after every line is settled: a sheet marked closed with adjustments still unwritten is
        // the one state nothing downstream could recover from.
        if (!count.Close(currentUser.UserId!.Value, now))
            return Result.Failure(VaultCountErrors.NotOpen);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Either the sheet moved — the other seller sharing this drawer closed it on their own
            // phone — or a balance did. Retry, do not merge: the quantities this read are stale, and
            // merging would double every difference.
            return Result.Failure(VaultErrors.BalanceChanged);
        }

        return Result.Success();
    }
}
