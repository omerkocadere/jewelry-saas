using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Review;

/// <summary>Whether the reviewer is approving or rejecting the transfer request.</summary>
public enum ReviewDecision
{
    Approve,
    Reject,
}

public sealed record ReviewTransferRequestCommand(int TransferRequestId, ReviewDecision Decision, string? ReviewNote)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    // An approved transfer rewrites Product.StoreId, which the inventory report groups by. The sales
    // reports have nothing to drop: a sold piece never moves, and they read the store off the fiş.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class ReviewTransferRequestCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IUserManager userManager,
    INotificationEventBus notificationEventBus
) : ICommandHandler<ReviewTransferRequestCommand>
{
    public async Task<Result> Handle(ReviewTransferRequestCommand request, CancellationToken cancellationToken)
    {
        // Single SQL: JOINs store names and collects item product IDs in one round-trip.
        // EF Core tracks the projected TransferRequest entity, so mutations below work normally.
        // ProductIds are loaded for both decisions: Approve needs them to mutate Product.StoreId;
        // Reject uses .Count in-memory — negligible overhead vs. a separate COUNT(*) subquery.
        var row = await dbContext
            .TransferRequests.Where(x => x.Id == request.TransferRequestId)
            .Select(x => new
            {
                TransferRequest = x,
                ProductIds = x.Items.Select(i => i.ProductId).ToList(),
                SourceStoreName = x.SourceStore!.Name,
                TargetStoreName = x.TargetStore!.Name,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return Result.Failure(TransferRequestErrors.NotFound(request.TransferRequestId));

        var transferRequest = row.TransferRequest;

        if (transferRequest.Status != TransferRequestStatus.Pending)
            return Result.Failure(TransferRequestErrors.NotPending);

        if (currentUser.IsStockOfficer && currentUser.StoreId != transferRequest.TargetStoreId)
            return Result.Failure(TransferRequestErrors.Forbidden);

        // A user cannot review their own request — EXCEPT TenantAdmins, who may review any
        // request in the tenant (including ones they created). StockOfficers must cancel instead.
        if (transferRequest.IsRequestedBy(currentUser.UserId) && !currentUser.IsTenantAdmin)
            return Result.Failure(TransferRequestErrors.Forbidden);

        int productCount;

        if (request.Decision == ReviewDecision.Approve)
        {
            var products = await dbContext
                .Products.Where(p => row.ProductIds.Contains(p.Id))
                .ToListAsync(cancellationToken);

            // A piece sold while the request waited stays where it was sold. The request is refused
            // whole rather than approved for the rest: it says how many pieces went, and one that
            // moved fewer would not be the request that was approved. Reject it and ask again.
            var soldCodes = products.Where(p => p.State == ProductState.Sold).Select(p => p.Code).ToList();

            if (soldCodes.Count > 0)
                return Result.Failure(TransferRequestErrors.ProductsSold(soldCodes));

            foreach (var product in products)
                product.StoreId = transferRequest.TargetStoreId;

            productCount = products.Count;
            transferRequest.Status = TransferRequestStatus.Approved;
        }
        else
        {
            // Reject: products stay where they are — no mutation needed.
            productCount = row.ProductIds.Count;
            transferRequest.Status = TransferRequestStatus.Rejected;
        }

        transferRequest.ReviewedByUserId = currentUser.UserId!.Value;
        transferRequest.ReviewedAt = DateTimeOffset.UtcNow;
        transferRequest.ReviewNote = request.ReviewNote;

        // Enrich the payload with human-readable names so the notification bell can render
        // "Source → Target · N ürün · Reviewer" without any extra client-side lookups.
        var payload = new TransferNotificationPayload(
            transferRequest.SourceStoreId,
            transferRequest.TargetStoreId,
            productCount,
            row.SourceStoreName,
            row.TargetStoreName,
            currentUser.FullName
        );

        var notificationType =
            request.Decision == ReviewDecision.Approve
                ? NotificationType.TransferRequestApproved
                : NotificationType.TransferRequestRejected;

        // Recipients = the requester + TenantAdmins + target-store StockOfficers (the same audience
        // that received TransferRequestCreated). Notifying admins/officers drives their sidebar badge
        // refresh via the SSE event — without it the badge never decreases for observers who didn't
        // review themselves. The requester may fall outside that audience (e.g. a source-store
        // officer), so prepend them explicitly; Distinct() dedups the overlap. Exclude only the
        // reviewer — pinging yourself about your own action is just noise.
        var recipientIds = (
            await userManager.GetTenantAdminsAndTargetStoreOfficersAsync(
                transferRequest.TargetStoreId,
                cancellationToken
            )
        )
            .Prepend(transferRequest.CreatedBy!.Value)
            .Distinct()
            .Where(id => id != currentUser.UserId)
            .ToList();

        var notifications = NotificationFanout.Rows(recipientIds, notificationType, transferRequest.Id, payload);

        dbContext.Notifications.AddRange(notifications);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another operation (Cancel, the opposite decision, or a duplicate) already changed
            // this row's RowVersion. Inform the caller so they can reload and retry.
            // Detach orphaned notifications so they aren't accidentally persisted by a later
            // SaveChangesAsync call on the same scoped DbContext.
            foreach (var n in notifications)
                dbContext.Entry(n).State = EntityState.Detached;
            return Result.Failure(TransferRequestErrors.StatusChanged);
        }

        // Publish SSE after commit — DB is consistent at this point.
        NotificationFanout.Publish(notificationEventBus, notifications);

        return Result.Success();
    }
}
