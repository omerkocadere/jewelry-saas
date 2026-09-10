using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Create;

/// <summary>One valuable to move, and how much of it.</summary>
public sealed record VaultTransferLine(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity
)
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);
}

/// <summary>
/// Moves value from one drawer to another.
/// </summary>
/// <param name="OccurredAt">
/// When the value physically changed hands. Defaults to now — a manager entering last night's handover
/// in the morning needs it dated last night, or both drawers' day totals are wrong forever.
/// </param>
/// <remarks>
/// <b>The value leaves the source drawer here, whatever the approval mode.</b> Under a mode that needs
/// no approval it lands in the target in the same transaction; under one that does, it waits in
/// transit. Either way the source is emptied at once, because a jeweler who has taken two çeyrek out of
/// the safe no longer has them in the safe.
/// </remarks>
public sealed record CreateVaultTransferCommand(
    int SourceVaultId,
    int TargetVaultId,
    IReadOnlyList<VaultTransferLine> Items,
    DateTimeOffset? OccurredAt,
    string? Description
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    // Writes vault movements, so the position replay behind them is now stale. It is the first
    // cached figure a drawer movement can invalidate — every other drawer figure is read live.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.VaultPosition];
}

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

        var mode = await ApprovalModeAsync(cancellationToken);

        // A manager-only shop refuses a plain seller here rather than in a policy: the rule is a tenant
        // setting, and a policy is compiled into the route for everyone.
        if (!mode.AnySellerMayInitiate() && !currentUser.IsAnyAdmin && !currentUser.IsStockOfficer)
            return Result.Failure<int>(VaultTransferErrors.PermissionRequired);

        // The caller has to be able to work the drawer the value leaves. Reaching the target is not
        // required — under an approval mode the receiving side is by definition somebody else.
        var sourceResult = await VaultAccess.FindWritableAsync(
            context,
            currentUser,
            request.SourceVaultId,
            cancellationToken
        );
        if (sourceResult.IsFailure)
            return Result.Failure<int>(sourceResult.Error);

        var target = await context.Vaults.FirstOrDefaultAsync(v => v.Id == request.TargetVaultId, cancellationToken);
        if (target is null)
            return Result.Failure<int>(VaultErrors.NotFound(request.TargetVaultId));

        if (!target.IsActive)
            return Result.Failure<int>(VaultErrors.Inactive);

        var source = sourceResult.Value;

        // Same store, and only between two drawers. The rule's own reason is that value crossing
        // branches is a physical journey somebody makes, and settling it with one tap would move metal
        // between towns with no record of the trip. A bank account stands in no branch and money
        // reaches it by wire, so neither half of that reasoning applies — which is why the null
        // StoreId is load-bearing rather than merely tidy. Written as a kind test rather than left to
        // the null comparison, because two accounts both carrying null would otherwise pass by
        // accident and read as a rule that had been thought about.
        if (source.Kind is VaultKind.Drawer && target.Kind is VaultKind.Drawer && source.StoreId != target.StoreId)
            return Result.Failure<int>(VaultTransferErrors.CrossStore);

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
        var needsApproval = mode.NeedsApproval();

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
            ct => WriteAsync(request, occurredAt, needsApproval, recipientIds, sourceName, targetName, ct),
            cancellationToken
        );

        if (written.IsFailure)
            return Result.Failure<int>(written.Error);

        // After the commit, never inside it: the execution strategy replays a transient failure, and a
        // publish inside the delegate would ring every phone twice for one transfer.
        VaultTransferAudience.Publish(
            notificationEventBus,
            written.Value.Rows,
            written.Value.Type,
            written.Value.Payload
        );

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
        Result<(int TransferId, List<Notification> Rows, string Payload, NotificationType Type)>
    > WriteAsync(
        CreateVaultTransferCommand request,
        DateTimeOffset occurredAt,
        bool needsApproval,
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
            [.. request.Items.Select(i => VaultTransferItem.Create(i.Asset, i.Quantity))],
            needsApproval
        );

        context.VaultTransfers.Add(transfer);

        // Saved before the movements so the transfer has an id: every movement points back at it, and
        // a movement whose SourceId is zero is one no cancellation can ever find to reverse.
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
            return Result.Failure<(int, List<Notification>, string, NotificationType)>(posted.Error);

        if (!needsApproval)
        {
            var landed = await VaultTransferPosting.PostAsync(
                context,
                vaultPosting,
                transfer,
                currentUser,
                VaultTransferPosting.Leg.IntoTarget,
                occurredAt,
                cancellationToken
            );
            if (landed.IsFailure)
                return Result.Failure<(int, List<Notification>, string, NotificationType)>(landed.Error);
        }

        var type = needsApproval ? NotificationType.VaultTransferCreated : NotificationType.VaultTransferApproved;

        var (rows, payload) = VaultTransferAudience.Build(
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
            // A drawer balance's RowVersion moved — someone else worked one of these drawers in the
            // same instant, and this write lost the race. Retryable and never merged: the quantity
            // this handler read is stale, and merging would invent metal. The failure also rolls the
            // transfer row back, so no header survives without the movements that explain it.
            return Result.Failure<(int, List<Notification>, string, NotificationType)>(VaultErrors.BalanceChanged);
        }

        return Result.Success((transfer.Id, rows, payload, type));
    }

    private async Task<VaultTransferApprovalMode> ApprovalModeAsync(CancellationToken cancellationToken)
    {
        var mode = await context
            .TenantSettings.AsNoTracking()
            .Select(s => (VaultTransferApprovalMode?)s.VaultTransferApprovalMode)
            .FirstOrDefaultAsync(cancellationToken);

        // No settings row yet: the stricter of the two immediate modes, never the looser. A shop that
        // has never opened the setting has not decided that any seller may move its metal.
        return mode ?? VaultTransferApprovalMode.RequirePermission;
    }
}
