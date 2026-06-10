using System.Text.Json;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Domain.Notifications;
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
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class ReviewTransferRequestCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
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
            productCount = await MoveProductsAsync(row.ProductIds, transferRequest.TargetStoreId, cancellationToken);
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
        var payload = JsonSerializer.Serialize(
            new TransferNotificationPayload(
                transferRequest.SourceStoreId,
                transferRequest.TargetStoreId,
                productCount,
                row.SourceStoreName,
                row.TargetStoreName,
                currentUser.FullName
            ),
            JsonDefaults.Web
        );

        var notificationType =
            request.Decision == ReviewDecision.Approve
                ? NotificationType.TransferRequestApproved
                : NotificationType.TransferRequestRejected;

        // Skip the notification when the reviewer IS the requester (a TenantAdmin reviewing
        // their own request) — pinging yourself about your own action is just noise.
        Notification? notification = null;
        if (transferRequest.CreatedBy != currentUser.UserId)
        {
            notification = new Notification
            {
                TenantId = currentUser.TenantId!.Value,
                RecipientUserId = transferRequest.CreatedBy!.Value,
                ReferenceId = transferRequest.Id,
                Type = notificationType,
                Payload = payload,
            };
            dbContext.Notifications.Add(notification);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another operation (Cancel, the opposite decision, or a duplicate) already changed
            // this row's RowVersion. Inform the caller so they can reload and retry.
            // Detach the orphaned notification so it isn't accidentally persisted by a later
            // SaveChangesAsync call on the same scoped DbContext.
            if (notification is not null)
                dbContext.Entry(notification).State = EntityState.Detached;
            return Result.Failure(TransferRequestErrors.StatusChanged);
        }

        // Publish SSE after commit — DB is consistent at this point.
        if (notification is not null)
            notificationEventBus.Publish(
                transferRequest.CreatedBy!.Value,
                new NotificationSseEvent(notification.Id, notificationType, notification.ReferenceId, payload)
            );

        return Result.Success();
    }

    // Moves every listed product to the target store and returns how many were updated.
    private async Task<int> MoveProductsAsync(
        IReadOnlyList<int> productIds,
        int targetStoreId,
        CancellationToken cancellationToken
    )
    {
        var products = await dbContext.Products.Where(p => productIds.Contains(p.Id)).ToListAsync(cancellationToken);

        foreach (var product in products)
            product.StoreId = targetStoreId;

        return products.Count;
    }
}
