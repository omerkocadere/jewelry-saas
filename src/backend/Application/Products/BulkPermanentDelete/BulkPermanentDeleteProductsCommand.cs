using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.BulkPermanentDelete;

public sealed record BulkDeleteResultDto(int DeletedCount);

public sealed record BulkPermanentDeleteProductsCommand(IReadOnlyList<int> ProductIds)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped;

internal sealed class BulkPermanentDeleteProductsCommandHandler(
    IApplicationDbContext context,
    ICacheService cacheService,
    ImageCleanupOrchestrator imageCleanup
) : ICommandHandler<BulkPermanentDeleteProductsCommand, BulkDeleteResultDto>
{
    public async Task<Result<BulkDeleteResultDto>> Handle(
        BulkPermanentDeleteProductsCommand request,
        CancellationToken cancellationToken
    )
    {
        // Load all products that are in trash and match the requested IDs.
        // Products in trash have State == Deleted but IsDeleted == false,
        // so they pass the soft-delete filter naturally.
        // For TenantAdmin: global tenant filter scopes results to their own tenant.
        // For SuperAdmin (no impersonation): filter is bypassed — IDs are used as the isolation boundary.
        // Note: RemoveRange is intercepted by SoftDeleteInterceptor → sets IsDeleted=true (row stays in DB).
        var products = await context
            .Products.Include(p => p.Images)
            .Where(p => request.ProductIds.Contains(p.Id) && p.State == ProductState.Deleted)
            .ToListAsync(cancellationToken);

        // Fail-fast: if any requested product is not found in trash, reject the entire operation
        if (products.Count != request.ProductIds.Count)
        {
            var foundIds = products.Select(p => p.Id).ToHashSet();
            var missingIds = request.ProductIds.Where(id => !foundIds.Contains(id)).ToList();
            return Result.Failure<BulkDeleteResultDto>(ProductErrors.BulkPermanentDeleteNotAllInTrash(missingIds));
        }

        // Collect ALL image keys before clearing collections
        var allImageKeys = products.SelectMany(p => p.Images.Select(i => i.ImageKey)).ToList();

        // Clear images and remove products in a single transaction
        foreach (var product in products)
        {
            product.Images.Clear();
        }

        context.Products.RemoveRange(products);

        // Commit DB transaction FIRST — if this fails, S3 remains untouched
        await context.SaveChangesAsync(cancellationToken);

        // Delete images from S3 AFTER successful DB transaction
        await imageCleanup.DeleteAndQueueFailuresAsync(
            allImageKeys,
            $"BulkDelete {products.Count} products",
            cancellationToken
        );

        // Invalidate per-tenant caches using product.TenantId.
        // CacheInvalidationBehaviour cannot be used here because it derives TenantId
        // from the current user — which is null for SuperAdmin.
        foreach (var tenantId in products.Select(p => p.TenantId).Distinct())
        {
            await cacheService.RemoveByTagAsync(
                CacheTags.ForTenant(tenantId, CacheTags.TenantReport),
                cancellationToken
            );
        }

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}
