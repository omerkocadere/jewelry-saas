using System.Text.Json;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Create;

public sealed record CreateTransferRequestCommand(int TargetStoreId, IReadOnlyList<int> ProductIds, string? Description)
    : ICommand<int>,
        ITenantScoped;

internal sealed class CreateTransferRequestCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IUserManager userManager,
    INotificationEventBus notificationEventBus
) : ICommandHandler<CreateTransferRequestCommand, int>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<int>> Handle(CreateTransferRequestCommand request, CancellationToken cancellationToken)
    {
        // 1. Verify target store exists (global tenant filter applies)
        var storeExists = await dbContext.Stores.AnyAsync(s => s.Id == request.TargetStoreId, cancellationToken);
        if (!storeExists)
            return Result.Failure<int>(TransferRequestErrors.TargetStoreNotFound);

        // 2. Load products (exclude deleted)
        var products = await dbContext
            .Products.Where(p => request.ProductIds.Contains(p.Id) && p.State != ProductState.Deleted)
            .ToListAsync(cancellationToken);

        if (products.Count != request.ProductIds.Count)
            return Result.Failure<int>(
                TransferRequestErrors.ProductsNotFound(request.ProductIds.Count - products.Count)
            );

        // 3. Determine source store
        int sourceStoreId;
        if (currentUser.IsStockOfficer)
        {
            sourceStoreId = currentUser.StoreId!.Value;
            if (products.Any(p => p.StoreId != sourceStoreId))
                return Result.Failure<int>(TransferRequestErrors.ProductsNotFromAssignedStore);
        }
        else
        {
            var storeIds = products.Select(p => p.StoreId).Distinct().ToList();
            if (storeIds.Count == 0)
                return Result.Failure<int>(TransferRequestErrors.NoProducts);
            if (storeIds.Count > 1)
                return Result.Failure<int>(TransferRequestErrors.MixedSourceStores);
            sourceStoreId = storeIds[0];
        }

        if (sourceStoreId == request.TargetStoreId)
            return Result.Failure<int>(TransferRequestErrors.SameStore);

        // Guard against double-pending: if any of these products are already in a Pending
        // transfer, approving both would silently overwrite Product.StoreId — data corruption.
        // Reject early instead. No explicit TenantId filter needed: TransferRequest implements
        // ITenantEntity and EF's global query filter scopes the join automatically.
        var conflictingCodes = await dbContext
            .TransferRequestItems.Where(i =>
                request.ProductIds.Contains(i.ProductId) && i.TransferRequest.Status == TransferRequestStatus.Pending
            )
            .Select(i => i.ProductCode)
            .ToListAsync(cancellationToken);

        if (conflictingCodes.Count > 0)
            return Result.Failure<int>(TransferRequestErrors.ProductsAlreadyInPendingTransfer(conflictingCodes));

        // 4. Find recipients: TenantAdmins of this tenant + StockOfficers of target store
        var recipientIds = await userManager.GetTenantAdminsAndTargetStoreOfficersAsync(
            currentUser.TenantId!.Value,
            request.TargetStoreId,
            cancellationToken
        );

        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // 5. Save transfer request — Id is set by EF Core after this call
        var transferRequest = new TransferRequest
        {
            SourceStoreId = sourceStoreId,
            TargetStoreId = request.TargetStoreId,
            Status = TransferRequestStatus.Pending,
            Description = request.Description,
            Items = [.. products.Select(p => new TransferRequestItem { ProductId = p.Id, ProductCode = p.Code })],
        };
        dbContext.TransferRequests.Add(transferRequest);
        await dbContext.SaveChangesAsync(cancellationToken);

        // 6. Persist notifications with real ReferenceId and Payload
        var payload = JsonSerializer.Serialize(
            new
            {
                sourceStoreId,
                targetStoreId = request.TargetStoreId,
                productCount = products.Count,
            },
            JsonOptions
        );
        var notifications = recipientIds
            .Select(userId => new Notification
            {
                RecipientUserId = userId,
                Type = NotificationType.TransferRequestCreated,
                ReferenceId = transferRequest.Id,
                Payload = payload,
            })
            .ToList();
        dbContext.Notifications.AddRange(notifications);
        await dbContext.SaveChangesAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        // 7. Publish SSE after commit — DB is consistent
        foreach (var notification in notifications)
            notificationEventBus.Publish(
                notification.RecipientUserId,
                new NotificationSseEvent(
                    notification.Id,
                    NotificationType.TransferRequestCreated,
                    notification.ReferenceId,
                    payload
                )
            );

        return Result.Success(transferRequest.Id);
    }
}
