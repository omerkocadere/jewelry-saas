using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Cancel;

/// <summary>
/// The sending side takes a pending transfer back: the value returns to the source drawer.
/// </summary>
/// <remarks>
/// Only the person who started it, or an admin — <see cref="VaultTransferAccess.CancelRefusal"/>, the
/// rule a transfer's reads answer with too. A receiving-side refusal is a rejection — a different
/// word for the tenant and a different row in the history, because "I changed my mind" and "I would not
/// accept this" are not the same thing to look back on.
///
/// <para>The same audience as a review is told (<see cref="VaultTransferAudience"/>): the receiving side
/// was counting this transfer as waiting for them, and without a word their "awaiting my review" badge
/// keeps counting work that no longer exists.</para>
/// </remarks>
public sealed record CancelVaultTransferCommand(int TransferId, string? Note) : ICommand, ITenantScoped;

internal sealed class CancelVaultTransferCommandHandler(
    IApplicationDbContext context,
    VaultPosting vaultPosting,
    ICurrentUser currentUser,
    IUserManager userManager,
    INotificationEventBus notificationEventBus,
    TimeProvider timeProvider
) : ICommandHandler<CancelVaultTransferCommand>
{
    public async Task<Result> Handle(CancelVaultTransferCommand request, CancellationToken cancellationToken)
    {
        var header = await context
            .VaultTransfers.AsNoTracking()
            .Where(t => t.Id == request.TransferId)
            .Select(t => new
            {
                t.Status,
                t.CreatedBy,
                t.SourceVaultId,
                t.TargetVaultId,
                SourceName = t.SourceVault!.Name,
                TargetName = t.TargetVault!.Name,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure(VaultTransferErrors.NotFound(request.TransferId));

        // The rule the transfer's own reads answered ahead of this tap (VaultTransferDto.CanCancel).
        if (VaultTransferAccess.CancelRefusal(header.Status, header.CreatedBy, currentUser) is { } refusal)
            return Result.Failure(refusal);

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

    /// <inheritdoc cref="Review.ReviewVaultTransferCommandHandler"/>
    /// <remarks>
    /// Loaded in here, not above: <c>ExecuteInTransactionAsync</c> clears the change tracker before
    /// each attempt, and a transfer read outside would be detached — its <c>Cancel</c> writing nothing
    /// at all, silently, while the reversal movements saved normally.
    /// </remarks>
    private async Task<Result<List<Notification>>> WriteAsync(
        CancelVaultTransferCommand request,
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

        if (!transfer.Cancel(currentUser.UserId!.Value, now, request.Note?.Trim()))
            return Result.Failure<List<Notification>>(VaultTransferErrors.NotPending);

        var posted = await VaultTransferPosting.PostAsync(
            context,
            vaultPosting,
            transfer,
            currentUser,
            VaultTransferPosting.Leg.BackToSource,
            now,
            cancellationToken
        );
        if (posted.IsFailure)
            return Result.Failure<List<Notification>>(posted.Error);

        var rows = VaultTransferAudience.Build(
            recipientIds,
            NotificationType.VaultTransferCancelled,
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
            return Result.Failure<List<Notification>>(VaultErrors.BalanceChanged);
        }

        return Result.Success(rows);
    }
}
