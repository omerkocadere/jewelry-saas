using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Review;

/// <summary>Whether the receiving side is accepting the value or sending it back.</summary>
public enum VaultTransferDecision
{
    Approve,
    Reject,
}

/// <summary>
/// The receiving side accepts a pending transfer — or refuses it, sending the value back.
/// </summary>
/// <remarks>
/// Every transfer is pending until this runs, so this is the whole of the bank-teller handover. The
/// receiving side is whoever works the target drawer (or an admin), and whoever started the transfer
/// may not review it — <see cref="VaultTransferAccess.ReviewRefusal"/>, the rule a transfer's reads
/// answer with too.
/// </remarks>
public sealed record ReviewVaultTransferCommand(int TransferId, VaultTransferDecision Decision, string? ReviewNote)
    : ICommand,
        ITenantScoped;

internal sealed class ReviewVaultTransferCommandHandler(
    IApplicationDbContext context,
    VaultPosting vaultPosting,
    ICurrentUser currentUser,
    IUserManager userManager,
    INotificationEventBus notificationEventBus,
    TimeProvider timeProvider
) : ICommandHandler<ReviewVaultTransferCommand>
{
    public async Task<Result> Handle(ReviewVaultTransferCommand request, CancellationToken cancellationToken)
    {
        var workable = context.Vaults.OfAnyKind().Accessible(currentUser);

        var header = await context
            .VaultTransfers.AsNoTracking()
            .Where(t => t.Id == request.TransferId)
            .Select(t => new
            {
                t.Status,
                t.SourceVaultId,
                t.TargetVaultId,
                t.CreatedBy,
                SourceName = t.SourceVault!.Name,
                TargetName = t.TargetVault!.Name,
                TargetIsActive = t.TargetVault.IsActive,
                // The receiving side is whoever works the target drawer — VaultAccess's rule, inlined,
                // which is what lets a store's staff accept a transfer into their kasa. Read here rather
                // than in the transaction because it is an authorization answer, not something being
                // written.
                MayReceive = workable.Any(w => w.Id == t.TargetVaultId),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure(VaultTransferErrors.NotFound(request.TransferId));

        // The rule the transfer's own reads answered ahead of this tap (VaultTransferDto.CanReview).
        if (
            VaultTransferAccess.ReviewRefusal(header.Status, header.CreatedBy, header.MayReceive, currentUser) is
            { } refusal
        )
            return Result.Failure(refusal);

        // A closed drawer takes no new movements, and the target may have been closed while the
        // transfer waited: accepted now, the value would land where no picker shows it and nothing can
        // move it out. Creation asks the same of the target. Refusing it stays open — that sends the
        // value back, which is exactly what a closed target needs.
        if (request.Decision == VaultTransferDecision.Approve && !header.TargetIsActive)
            return Result.Failure(VaultErrors.Inactive);

        var recipientIds = await VaultTransferAudience.RecipientsAsync(
            context,
            userManager,
            header.SourceVaultId,
            header.TargetVaultId,
            currentUser.UserId,
            cancellationToken
        );

        var written = await context.ExecuteInTransactionAsync(
            ct => WriteAsync(request, recipientIds, header.SourceName, header.TargetName, ct),
            cancellationToken
        );

        if (written.IsFailure)
            return Result.Failure(written.Error);

        // After the commit, never inside it: the execution strategy replays a transient failure.
        NotificationFanout.Publish(notificationEventBus, written.Value);

        return Result.Success();
    }

    /// <remarks>
    /// The transfer is re-read in here, tracked. <c>ExecuteInTransactionAsync</c> clears the change
    /// tracker before each attempt, so the header loaded above is detached by the time this runs —
    /// and detachment is asymmetric: rows this adds still save, while <c>transfer.Approve(...)</c>
    /// would write nothing at all, silently, leaving movements behind a transfer still marked pending.
    /// </remarks>
    private async Task<Result<List<Notification>>> WriteAsync(
        ReviewVaultTransferCommand request,
        IReadOnlyList<int> recipientIds,
        string sourceName,
        string targetName,
        CancellationToken cancellationToken
    )
    {
        var transfer = await context
            .VaultTransfers.Include(t => t.Items)
            .FirstOrDefaultAsync(t => t.Id == request.TransferId, cancellationToken);

        if (transfer is null)
            return Result.Failure<List<Notification>>(VaultTransferErrors.NotFound(request.TransferId));

        var now = timeProvider.GetUtcNow();
        var note = request.ReviewNote?.Trim();
        var approving = request.Decision == VaultTransferDecision.Approve;

        var moved = approving
            ? transfer.Approve(currentUser.UserId!.Value, now, note)
            : transfer.Reject(currentUser.UserId!.Value, now, note);

        // Someone accepted, refused or took it back between the check above and this read. An ordinary
        // race between two people looking at the same list, and neither of them did anything wrong.
        if (!moved)
            return Result.Failure<List<Notification>>(VaultTransferErrors.NotPending);

        var posted = await VaultTransferPosting.PostAsync(
            context,
            vaultPosting,
            transfer,
            currentUser,
            approving ? VaultTransferPosting.Leg.IntoTarget : VaultTransferPosting.Leg.BackToSource,
            // Dated now, not at the transfer's OccurredAt: this is when the value actually landed, and
            // back-dating it into a day whose totals are already read would move a figure a jeweler
            // has closed their books on.
            now,
            cancellationToken
        );
        if (posted.IsFailure)
            return Result.Failure<List<Notification>>(posted.Error);

        var type = approving ? NotificationType.VaultTransferApproved : NotificationType.VaultTransferRejected;

        var rows = VaultTransferAudience.Build(
            recipientIds,
            type,
            transfer,
            sourceName,
            targetName,
            currentUser.FullName
        );

        context.Notifications.AddRange(rows);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Either the transfer's RowVersion moved — someone reviewed it in the same instant — or a
            // drawer balance did. Both are retryable and neither may be merged: the quantity this read
            // is stale, and merging would invent metal.
            return Result.Failure<List<Notification>>(VaultErrors.BalanceChanged);
        }

        return Result.Success(rows);
    }
}
