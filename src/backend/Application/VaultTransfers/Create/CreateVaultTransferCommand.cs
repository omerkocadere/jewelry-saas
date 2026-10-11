using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Create;

/// <summary>
/// Moves value from one drawer to another.
/// </summary>
/// <param name="OccurredAt">
/// When the value physically changed hands. Defaults to now — a manager entering last night's handover
/// in the morning needs it dated last night, or both drawers' day totals are wrong forever.
/// </param>
/// <remarks>
/// <para><b>The value leaves the source drawer here and waits in transit</b> until the receiving side
/// accepts it. The source is emptied at once, because a jeweler who has taken two çeyrek out of the
/// safe no longer has them in the safe.</para>
///
/// <para><b>One rule for every transfer</b>, between two drawers of one store or of two, and between a
/// drawer and a bank account. Who may start one is who may work the source (<c>VaultAccess</c>) and
/// who may accept one is who may work the target — there is no tenant setting and no cross-store
/// refusal, because the acceptance is the record of the trip that refusal was standing in for. What
/// the sender may <i>name</i> as the target is the transfer picker's list
/// (<c>VaultTransferAccess.NameableBy</c>): another store's kasa, never its other drawers or the
/// shop's accounts unless they are an admin.</para>
/// </remarks>
public sealed record CreateVaultTransferCommand(
    int SourceVaultId,
    int TargetVaultId,
    IReadOnlyList<ValuableLineInput> Items,
    DateTimeOffset? OccurredAt,
    string? Description
) : ICommand<int>, ITenantScoped;

internal sealed class CreateVaultTransferCommandHandler(
    IApplicationDbContext context,
    VaultPosting vaultPosting,
    ICurrentUser currentUser,
    IUserManager userManager,
    INotificationEventBus notificationEventBus,
    IGoldCoinCatalog coinCatalog,
    TimeProvider timeProvider
) : ICommandHandler<CreateVaultTransferCommand, int>
{
    public async Task<Result<int>> Handle(CreateVaultTransferCommand request, CancellationToken cancellationToken)
    {
        if (request.SourceVaultId == request.TargetVaultId)
            return Result.Failure<int>(VaultTransferErrors.SameVault);

        // The caller has to be able to work the drawer the value leaves. Reaching the target is not
        // required — the receiving side is by definition somebody else.
        var sourceResult = await VaultAccess.FindWritableAsync(
            context,
            currentUser,
            request.SourceVaultId,
            cancellationToken
        );
        if (sourceResult.IsFailure)
            return Result.Failure<int>(sourceResult.Error);

        // The target is one the caller may name: the picker's rule, applied here because the picker is
        // only a screen. Outside it reads exactly as an id that names nothing.
        var workable = context.Vaults.OfAnyKind().Accessible(currentUser);

        var target = await context
            .Vaults.OfAnyKind()
            .NameableBy(workable, currentUser)
            .FirstOrDefaultAsync(v => v.Id == request.TargetVaultId, cancellationToken);
        if (target is null)
            return Result.Failure<int>(VaultErrors.NotFound(request.TargetVaultId));

        if (!target.IsActive)
            return Result.Failure<int>(VaultErrors.Inactive);

        var source = sourceResult.Value;

        var assets = request.Items.Select(i => i.Asset).ToList();

        if (assets.Distinct().Count() != assets.Count)
            return Result.Failure<int>(VaultTransferErrors.DuplicateAsset);

        // Neither end may be handed something it cannot hold. A bank account takes its own money and
        // nothing else — no branch will accept three çeyrek — and the source is asked as well as the
        // target, because a transfer out of an account it could not have held would be describing a
        // balance that never existed.
        if (assets.Any(asset => !source.Holds(asset) || !target.Holds(asset)))
            return Result.Failure<int>(VaultErrors.BankHoldsOnlyItsOwnMoney);

        // The validator has checked every line's shape; this catches the one thing it cannot — a coin
        // id that is well-formed and names nothing. Names the id that is actually missing, which the
        // count-and-compare it replaces could not: that one always reported the first id on the fiş.
        var known = await coinCatalog.EnsureKnownAsync(assets.SelectMany(a => a.CoinIds()), cancellationToken);
        if (known.IsFailure)
            return Result.Failure<int>(known.Error);

        var occurredAt = request.OccurredAt ?? timeProvider.GetUtcNow();

        var recipientIds = await VaultTransferAudience.RecipientsAsync(
            context,
            userManager,
            request.SourceVaultId,
            request.TargetVaultId,
            currentUser.UserId,
            cancellationToken
        );

        // Names for the payload are read here, while both drawers are in hand.
        var sourceName = source.Name;
        var targetName = target.Name;

        var written = await context.ExecuteInTransactionAsync(
            ct => WriteAsync(request, occurredAt, recipientIds, sourceName, targetName, ct),
            cancellationToken
        );

        if (written.IsFailure)
            return Result.Failure<int>(written.Error);

        // After the commit, never inside it: the execution strategy replays a transient failure, and a
        // publish inside the delegate would ring every phone twice for one transfer.
        NotificationFanout.Publish(notificationEventBus, written.Value.Rows);

        return Result.Success(written.Value.TransferId);
    }

    /// <summary>
    /// Everything is loaded and written in here.
    /// </summary>
    /// <remarks>
    /// <c>ExecuteInTransactionAsync</c> clears the change tracker before each attempt, so an entity
    /// read outside it is detached by the time this runs — and detachment is asymmetric: rows this
    /// method <c>Add</c>s still save, while every <i>mutation</i> writes nothing at all, silently. The
    /// drawer balances this touches are mutations, so they are loaded by <c>VaultPosting</c> from
    /// inside.
    /// </remarks>
    private async Task<
        Result<(int TransferId, List<Notification> Rows)>
    > WriteAsync(
        CreateVaultTransferCommand request,
        DateTimeOffset occurredAt,
        IReadOnlyList<int> recipientIds,
        string sourceName,
        string targetName,
        CancellationToken cancellationToken
    )
    {
        var transfer = VaultTransfer.Start(
            request.SourceVaultId,
            request.TargetVaultId,
            occurredAt,
            request.Description?.Trim(),
            [.. request.Items.Select(i => VaultTransferItem.Create(i.Asset, i.Quantity))]
        );

        context.VaultTransfers.Add(transfer);

        // Saved before the movements so the transfer has an id: the transaction at each end points
        // back at it, and one naming source 0 is one no cancellation can ever find to send back.
        await context.SaveChangesAsync(cancellationToken);

        var posted = await VaultTransferPosting.PostAsync(
            context,
            vaultPosting,
            transfer,
            currentUser,
            VaultTransferPosting.Leg.OutOfSource,
            occurredAt,
            cancellationToken
        );
        if (posted.IsFailure)
            return Result.Failure<(int, List<Notification>)>(posted.Error);

        var rows = VaultTransferAudience.Build(
            recipientIds,
            NotificationType.VaultTransferCreated,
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
            // A drawer balance's RowVersion moved — someone else worked one of these drawers in the
            // same instant, and this write lost the race. Retryable and never merged: the quantity
            // this handler read is stale, and merging would invent metal. The failure also rolls the
            // transfer row back, so no header survives without the movements that explain it.
            return Result.Failure<(int, List<Notification>)>(VaultErrors.BalanceChanged);
        }

        return Result.Success((transfer.Id, rows));
    }
}
