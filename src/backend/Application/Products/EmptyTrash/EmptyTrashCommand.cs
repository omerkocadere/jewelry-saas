using KuyumSmart.Application.Products.BulkPermanentDelete;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.EmptyTrash;

public sealed record EmptyTrashCommand(int? StoreId = null, int? TenantId = null)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped,
        IOpenToSuperAdmin;

internal sealed class EmptyTrashCommandHandler(
    IApplicationDbContext context,
    ICacheService cacheService,
    IProductImageService imageService
) : ICommandHandler<EmptyTrashCommand, BulkDeleteResultDto>
{
    public async Task<Result<BulkDeleteResultDto>> Handle(
        EmptyTrashCommand request,
        CancellationToken cancellationToken
    )
    {
        // Whose bin. The platform stands in no tenant and reads across tenants, so it names the one it empties:
        // every tenant's bin at once is never what anyone meant. A tenant empties its own, whatever it names —
        // the data scope's tenant, never the request's, so a TenantAdmin cannot reach another tenant's bin or cache.
        var acrossTenants = context.DataScope.IsPlatform;
        if (acrossTenants && request.TenantId is null)
        {
            return Result.Failure<BulkDeleteResultDto>(ProductErrors.EmptyTrashRequiresTenantSelection);
        }

        var tenantId = acrossTenants ? request.TenantId!.Value : context.DataScope.TenantId!.Value;
        var tenantProducts = context.Products.WithinScope().Where(p => p.TenantId == tenantId);

        // Load all trashed products for the tenant, optionally filtered by store.
        // Products in trash have State == Deleted but IsDeleted == false,
        // so they pass the soft-delete filter naturally.
        var products = await tenantProducts
            .Include(p => p.Images)
            .Where(p => p.State == ProductState.Deleted)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .ToListAsync(cancellationToken);

        if (products.Count == 0)
        {
            return Result.Success(new BulkDeleteResultDto(0));
        }

        // Destroy products + images (DB first, then object storage). See ProductHandlerHelpers.PurgeProductsAsync.
        var purged = await ProductHandlerHelpers.PurgeProductsAsync(context, imageService, products, cancellationToken);
        if (purged.IsFailure)
            return Result.Failure<BulkDeleteResultDto>(purged.Error);

        // The tenant whose bin was emptied, chosen above.
        await cacheService.RemoveByTagAsync(CacheTags.ForTenant(tenantId, CacheTags.TenantReport), cancellationToken);

        // The sales report too: purging is the one product operation that removes a row the report
        // still counts. Trashing only moves State, which the sales query deliberately ignores.
        await cacheService.RemoveByTagAsync(CacheTags.ForTenant(tenantId, CacheTags.SalesReport), cancellationToken);

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}
