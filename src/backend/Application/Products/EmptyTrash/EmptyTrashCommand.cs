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
    ICurrentUser currentUser,
    ICacheService cacheService,
    IProductImageService imageService
) : ICommandHandler<EmptyTrashCommand, BulkDeleteResultDto>
{
    public async Task<Result<BulkDeleteResultDto>> Handle(
        EmptyTrashCommand request,
        CancellationToken cancellationToken
    )
    {
        // Whose bin. The platform stands in no shop and reads across shops, so it names the one it empties:
        // every shop's bin at once is never what anyone meant. A shop empties its own, whatever it names —
        // the identity's shop, never the request's, so a TenantAdmin cannot reach another shop's bin or cache.
        var acrossShops = context.DataScope.IsPlatform;
        if (acrossShops && request.TenantId is null)
        {
            return Result.Failure<BulkDeleteResultDto>(ProductErrors.EmptyTrashRequiresTenantSelection);
        }

        var shopId = acrossShops ? request.TenantId!.Value : currentUser.TenantId!.Value;
        var shopProducts = acrossShops
            ? context.Products.AcrossShops().Where(p => p.TenantId == shopId)
            : context.Products;

        // Load all trashed products for the shop, optionally filtered by store.
        // Products in trash have State == Deleted but IsDeleted == false,
        // so they pass the soft-delete filter naturally.
        var products = await shopProducts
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

        // The shop whose bin was emptied, chosen above.
        await cacheService.RemoveByTagAsync(CacheTags.ForTenant(shopId, CacheTags.TenantReport), cancellationToken);

        // The sales report too: purging is the one product operation that removes a row the report
        // still counts. Trashing only moves State, which the sales query deliberately ignores.
        await cacheService.RemoveByTagAsync(CacheTags.ForTenant(shopId, CacheTags.SalesReport), cancellationToken);

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}
