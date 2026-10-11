using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.BulkPermanentDelete;

public sealed record BulkDeleteResultDto(int DeletedCount);

public sealed record BulkPermanentDeleteProductsCommand(IReadOnlyList<int> ProductIds)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped,
        IOpenToSuperAdmin;

internal sealed class BulkPermanentDeleteProductsCommandHandler(
    IApplicationDbContext context,
    ICacheService cacheService,
    IProductImageService imageService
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

        // Destroy products + images (DB first, then object storage). See ProductHandlerHelpers.PurgeProductsAsync.
        var purged = await ProductHandlerHelpers.PurgeProductsAsync(context, imageService, products, cancellationToken);
        if (purged.IsFailure)
            return Result.Failure<BulkDeleteResultDto>(purged.Error);

        // Invalidate per-tenant caches using product.TenantId.
        // CacheInvalidationBehaviour cannot be used here because it derives TenantId
        // from the current user — which is null for SuperAdmin.
        // The sales report too: purging is the one product operation that removes a row the report
        // still counts. Trashing only moves State, which the sales query deliberately ignores.
        foreach (var tenantId in products.Select(p => p.TenantId).Distinct())
        {
            await cacheService.RemoveByTagAsync(
                CacheTags.ForTenant(tenantId, CacheTags.TenantReport),
                cancellationToken
            );
            await cacheService.RemoveByTagAsync(
                CacheTags.ForTenant(tenantId, CacheTags.SalesReport),
                cancellationToken
            );
        }

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}
