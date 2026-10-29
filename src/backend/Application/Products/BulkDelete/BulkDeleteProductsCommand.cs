using KuyumSmart.Application.Products.BulkPermanentDelete;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.BulkDelete;

public sealed record BulkDeleteProductsCommand(IReadOnlyList<int> ProductIds)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped,
        IOpenToSuperAdmin;

internal sealed class BulkDeleteProductsCommandHandler(
    IApplicationDbContext context,
    ICacheService cacheService,
    TimeProvider timeProvider
) : ICommandHandler<BulkDeleteProductsCommand, BulkDeleteResultDto>
{
    public async Task<Result<BulkDeleteResultDto>> Handle(
        BulkDeleteProductsCommand request,
        CancellationToken cancellationToken
    )
    {
        // Load active products that match the requested IDs.
        // Skip products already in Deleted state (already in trash) — not an error.
        // The ids are the boundary: a shop finds its own through the tenant filter, the platform any shop's.
        var products = await (context.DataScope.IsPlatform ? context.Products.AcrossShops() : context.Products)
            .Where(p => request.ProductIds.Contains(p.Id) && p.State != ProductState.Deleted)
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();

        foreach (var product in products)
        {
            // Move to trash (Deleted state) — NOT yet soft deleted.
            // IsDeleted remains false so the user can restore within 30 days.
            // SoftDeleteInterceptor sets IsDeleted=true only on permanent deletion.
            product.State = ProductState.Deleted;
            product.TrashedAt = now;
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // One of the pieces changed state under this write — sold at a till, most likely. The save
            // is one transaction, so none was trashed. Retry, do not merge.
            return Result.Failure<BulkDeleteResultDto>(ProductErrors.StateChanged);
        }

        // Invalidated by each product's own tenant, not through ICacheInvalidating: that behaviour takes
        // the tenant from the caller, which a shopless SuperAdmin does not have, and skips the work.
        foreach (var tenantId in products.Select(p => p.TenantId).Distinct())
            await cacheService.RemoveByTagAsync(
                CacheTags.ForTenant(tenantId, CacheTags.TenantReport),
                cancellationToken
            );

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}
