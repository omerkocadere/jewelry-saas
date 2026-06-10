using System.Text.Json;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Approve;

public sealed record ApproveTransferRequestCommand(int TransferRequestId, string? ReviewNote)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class ApproveTransferRequestCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    INotificationEventBus notificationEventBus
) : ICommandHandler<ApproveTransferRequestCommand>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result> Handle(ApproveTransferRequestCommand request, CancellationToken cancellationToken)
    {
        var transferRequest = await dbContext
            .TransferRequests.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == request.TransferRequestId, cancellationToken);

        if (transferRequest is null)
            return Result.Failure(TransferRequestErrors.NotFound(request.TransferRequestId));

        if (transferRequest.Status != TransferRequestStatus.Pending)
            return Result.Failure(TransferRequestErrors.NotPending);

        if (currentUser.IsStockOfficer && currentUser.StoreId != transferRequest.TargetStoreId)
            return Result.Failure(TransferRequestErrors.Forbidden);

        // A user cannot approve their own transfer request — they must cancel it instead.
        if (transferRequest.IsRequestedBy(currentUser.UserId))
            return Result.Failure(TransferRequestErrors.Forbidden);

        var productIds = transferRequest.Items.Select(i => i.ProductId).ToList();
        var products = await dbContext.Products.Where(p => productIds.Contains(p.Id)).ToListAsync(cancellationToken);

        foreach (var product in products)
            product.StoreId = transferRequest.TargetStoreId;

        transferRequest.Status = TransferRequestStatus.Approved;
        transferRequest.ReviewedByUserId = currentUser.UserId!.Value;
        transferRequest.ReviewedAt = DateTimeOffset.UtcNow;
        transferRequest.ReviewNote = request.ReviewNote;

        var payload = JsonSerializer.Serialize(
            new { targetStoreId = transferRequest.TargetStoreId, productCount = products.Count },
            JsonOptions
        );

        var notification = new Notification
        {
            TenantId = currentUser.TenantId!.Value,
            RecipientUserId = transferRequest.CreatedBy!.Value,
            ReferenceId = transferRequest.Id,
            Type = NotificationType.TransferRequestApproved,
            Payload = payload,
        };
        dbContext.Notifications.Add(notification);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another operation (Cancel, Reject, or a duplicate Approve) already changed
            // this row's RowVersion. Inform the caller so they can reload and retry.
            // Detach the orphaned notification so it isn't accidentally persisted by a later
            // SaveChangesAsync call on the same scoped DbContext.
            dbContext.Entry(notification).State = EntityState.Detached;
            return Result.Failure(TransferRequestErrors.StatusChanged);
        }

        notificationEventBus.Publish(
            transferRequest.CreatedBy!.Value,
            new NotificationSseEvent(
                notification.Id,
                NotificationType.TransferRequestApproved,
                notification.ReferenceId,
                payload
            )
        );

        return Result.Success();
    }
}
