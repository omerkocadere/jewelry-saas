using System.Text.Json;
using KuyumSmart.Application.Transfers.Common;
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
    public async Task<Result<int>> Handle(CreateTransferRequestCommand request, CancellationToken cancellationToken)
    {
        // 1. Verify target store exists and grab its name for the notification payload in one shot.
        var targetStore = await dbContext
            .Stores.Where(s => s.Id == request.TargetStoreId)
            .Select(s => new { s.Id, s.Name })
            .FirstOrDefaultAsync(cancellationToken);

        if (targetStore is null)
            return Result.Failure<int>(TransferRequestErrors.TargetStoreNotFound);

        // 2. Deduplicate up front so the SQL IN (...) is clean and the count comparison below is trivial.
        // The validator rejects duplicates, but deduplicating here makes this method self-contained.
        var productIds = request.ProductIds.Distinct().ToList();

        // Load products, source store name, and conflict flag in a single query.
        // Product.Store navigation provides the source store name via JOIN.
        // The correlated EXISTS subquery replaces the separate TransferRequestItems round-trip.
        var productRows = await dbContext
            .Products.Where(p => productIds.Contains(p.Id) && p.State != ProductState.Deleted)
            .Select(p => new
            {
                p.Id,
                p.Code,
                p.StoreId,
                p.GrossWeight,
                p.NetWeight,
                SourceStoreName = p.Store!.Name,
                HasPendingTransfer = dbContext.TransferRequestItems.Any(i =>
                    i.ProductId == p.Id && i.TransferRequest.Status == TransferRequestStatus.Pending
                ),
            })
            .ToListAsync(cancellationToken);

        if (productRows.Count != productIds.Count)
            return Result.Failure<int>(TransferRequestErrors.ProductsNotFound(productIds.Count - productRows.Count));

        // 3. Determine source store
        int sourceStoreId;
        if (currentUser.IsStockOfficer)
        {
            sourceStoreId = currentUser.StoreId!.Value;
            if (productRows.Any(p => p.StoreId != sourceStoreId))
                return Result.Failure<int>(TransferRequestErrors.ProductsNotFromAssignedStore);
        }
        else
        {
            var storeIds = productRows.Select(p => p.StoreId).Distinct().ToList();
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
        // Reject early instead. HasPendingTransfer was resolved via EXISTS in the products query above.
        var conflictingCodes = productRows.Where(p => p.HasPendingTransfer).Select(p => p.Code).ToList();

        if (conflictingCodes.Count > 0)
            return Result.Failure<int>(TransferRequestErrors.ProductsAlreadyInPendingTransfer(conflictingCodes));

        // 4. Find recipients: TenantAdmins of this tenant + StockOfficers of target store.
        // Exclude the requester — notifying someone about their own action is noise.
        var recipientIds = (
            await userManager.GetTenantAdminsAndTargetStoreOfficersAsync(request.TargetStoreId, cancellationToken)
        )
            .Where(id => id != currentUser.UserId)
            .ToList();

        // 5. Build the notification payload up front (pure, no DB) so it can be reused inside the
        // retriable block and for the post-commit SSE publish.
        // Enrich the payload with human-readable names so the notification bell can render
        // "Source → Target · N ürün · Requester" without any extra client-side lookups.
        // Store names are already in hand — no extra DB round-trip needed.
        // All products are from the same store (validated above), so any row carries the source name.
        var payload = JsonSerializer.Serialize(
            new TransferNotificationPayload(
                sourceStoreId,
                request.TargetStoreId,
                productRows.Count,
                productRows[0].SourceStoreName,
                targetStore.Name,
                currentUser.FullName
            ),
            JsonDefaults.Web
        );

        // Retry-on-failure is enabled, so the manual transaction runs through the execution strategy
        // as a single retriable unit. The block is DB-only; the SSE publish (a non-idempotent side
        // effect) is deliberately kept OUTSIDE the delegate so a transient-failure replay can't
        // double-publish notifications.
        var txResult = await dbContext.ExecuteInTransactionAsync<(int Id, List<Notification> Notifications)>(
            async ct =>
            {
                // 6. Save transfer request — Id is set by EF Core after this call
                var transferRequest = new TransferRequest
                {
                    SourceStoreId = sourceStoreId,
                    TargetStoreId = request.TargetStoreId,
                    Status = TransferRequestStatus.Pending,
                    Description = request.Description,
                    Items =
                    [
                        .. productRows.Select(p => new TransferRequestItem
                        {
                            ProductId = p.Id,
                            ProductCode = p.Code,
                            // Snapshot the weights at request time so the transfer's totals never drift
                            // if the product is later edited or deleted.
                            GrossWeight = p.GrossWeight,
                            NetWeight = p.NetWeight,
                        }),
                    ],
                };
                dbContext.TransferRequests.Add(transferRequest);
                await dbContext.SaveChangesAsync(ct);

                // 7. Persist notifications with real ReferenceId and Payload.
                var created = recipientIds
                    .Select(userId => new Notification
                    {
                        RecipientUserId = userId,
                        Type = NotificationType.TransferRequestCreated,
                        ReferenceId = transferRequest.Id,
                        Payload = payload,
                    })
                    .ToList();
                dbContext.Notifications.AddRange(created);
                await dbContext.SaveChangesAsync(ct);

                return Result.Success((transferRequest.Id, created));
            },
            cancellationToken
        );

        if (txResult.IsFailure)
            return Result.Failure<int>(txResult.Error);

        // 8. Publish SSE after commit — DB is consistent
        PublishCreatedEvents(txResult.Value.Notifications, payload);

        return Result.Success(txResult.Value.Id);
    }

    /// <summary>Pushes a real-time "created" event to every recipient over SSE.</summary>
    private void PublishCreatedEvents(List<Notification> notifications, string payload)
    {
        foreach (var notification in notifications)
            notificationEventBus.Publish(
                notification.RecipientUserId,
                new NotificationSseEvent(
                    notification.Id,
                    NotificationType.TransferRequestCreated,
                    notification.ReferenceId,
                    payload,
                    notification.Created
                )
            );
    }
}
