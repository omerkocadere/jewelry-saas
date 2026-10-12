using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.BulkMoveToStore;

public sealed record BulkMoveResultDto(int MovedCount);

public sealed record BulkMoveProductsToStoreCommand(IReadOnlyList<int> ProductIds, int TargetStoreId)
    : ICommand<BulkMoveResultDto>,
        ITenantScoped,
        ICacheInvalidating
{
    // The inventory report groups by the card's store. The sales reports have nothing to drop: a sold
    // piece never moves, and they read the store off the fiş.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class BulkMoveProductsToStoreCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<BulkMoveProductsToStoreCommand, BulkMoveResultDto>
{
    public async Task<Result<BulkMoveResultDto>> Handle(
        BulkMoveProductsToStoreCommand request,
        CancellationToken cancellationToken
    )
    {
        // StockOfficer may only move products to their own assigned store.
        if (currentUser.IsStockOfficer && request.TargetStoreId != currentUser.StoreId!.Value)
            return Result.Failure<BulkMoveResultDto>(ProductErrors.StoreForbidden);

        // Validate that the target store exists within the current tenant.
        // Global tenant query filter automatically scopes Stores to the current user's tenant,
        // so a TenantAdmin cannot move products to a different tenant's store.
        var storeExists = await context.Stores.AnyAsync(s => s.Id == request.TargetStoreId, cancellationToken);

        if (!storeExists)
        {
            return Result.Failure<BulkMoveResultDto>(ProductErrors.BulkMoveStoreNotFound);
        }

        // Load all requested products that are NOT in trash.
        // Global tenant filter scopes results to the current user's tenant automatically.
        // Trashed products (State == Deleted) are excluded — moving them makes no sense
        // and would bypass the trash/restore lifecycle.
        var products = await context
            .Products.Where(p => request.ProductIds.Contains(p.Id) && p.State != ProductState.Deleted)
            .ToListAsync(cancellationToken);

        // Fail-fast: if any requested product ID is not found (or is in trash), reject the entire operation.
        if (products.Count != request.ProductIds.Count)
        {
            var foundIds = products.Select(p => p.Id).ToHashSet();
            var missingIds = request.ProductIds.Where(id => !foundIds.Contains(id)).ToList();
            return Result.Failure<BulkMoveResultDto>(ProductErrors.BulkMoveProductsNotFound(missingIds));
        }

        // StockOfficer may only move products belonging to their assigned store.
        if (currentUser.IsStockOfficer && products.Any(p => p.StoreId != currentUser.StoreId!.Value))
            return Result.Failure<BulkMoveResultDto>(ProductErrors.StoreForbidden);

        // A sold piece does not move: the store it was sold from is sealed with its sale. What the
        // product form refuses for one piece is refused here for the batch that names it.
        if (products.Any(p => p.State == ProductState.Sold && p.StoreId != request.TargetStoreId))
            return Result.Failure<BulkMoveResultDto>(ProductErrors.SealedStore);

        // Count only products that will actually change store — EF change tracker silently
        // omits unchanged entities (same StoreId → no UPDATE), but products.Count would
        // overreport by including those no-op records.
        var movedCount = products.Count(p => p.StoreId != request.TargetStoreId);

        foreach (var product in products)
        {
            product.StoreId = request.TargetStoreId;
        }

        // AuditableEntityInterceptor sets LastModified* fields automatically on SaveChanges.
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // One of the pieces changed state under this write — sold at a till, most likely. The save
            // is one transaction, so none was moved. Retry, do not merge.
            return Result.Failure<BulkMoveResultDto>(ProductErrors.StateChanged);
        }

        return Result.Success(new BulkMoveResultDto(movedCount));
    }
}
