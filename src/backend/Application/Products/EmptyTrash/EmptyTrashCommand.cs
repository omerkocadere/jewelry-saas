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
        // SuperAdmin bypasses the global tenant query filter (CurrentTenantId == null → all rows pass).
        // Require an explicit TenantId to prevent accidental cross-tenant deletion.
        if (currentUser.IsSuperAdmin && !request.TenantId.HasValue)
        {
            return Result.Failure<BulkDeleteResultDto>(ProductErrors.EmptyTrashRequiresTenantSelection);
        }

        // Load all trashed products for the tenant, optionally filtered by store.
        // Products in trash have State == Deleted but IsDeleted == false,
        // so they pass the soft-delete filter naturally.
        var query = context.Products.Include(p => p.Images).Where(p => p.State == ProductState.Deleted);

        // For SuperAdmin the global tenant filter is bypassed, so we apply it explicitly.
        // TenantId.HasValue is guaranteed here: the guard above ensures SuperAdmin must provide one.
        if (currentUser.IsSuperAdmin)
        {
            query = query.Where(p => p.TenantId == request.TenantId!.Value);
        }

        if (request.StoreId.HasValue)
        {
            query = query.Where(p => p.StoreId == request.StoreId.Value);
        }

        var products = await query.ToListAsync(cancellationToken);

        if (products.Count == 0)
        {
            return Result.Success(new BulkDeleteResultDto(0));
        }

        // Destroy products + images (DB first, then object storage). See ProductHandlerHelpers.PurgeProductsAsync.
        var purged = await ProductHandlerHelpers.PurgeProductsAsync(context, imageService, products, cancellationToken);
        if (purged.IsFailure)
            return Result.Failure<BulkDeleteResultDto>(purged.Error);

        // Always derive the tenant ID to invalidate from the authenticated identity, not the
        // request body, to prevent a TenantAdmin from supplying a foreign TenantId and
        // disrupting another tenant's cache. For SuperAdmin the guard above ensures HasValue.
        var targetTenantId = currentUser.IsSuperAdmin ? request.TenantId!.Value : currentUser.TenantId!.Value;
        await cacheService.RemoveByTagAsync(
            CacheTags.ForTenant(targetTenantId, CacheTags.TenantReport),
            cancellationToken
        );

        // The sales report too: purging is the one product operation that removes a row the report
        // still counts. Trashing only moves State, which the sales query deliberately ignores.
        await cacheService.RemoveByTagAsync(
            CacheTags.ForTenant(targetTenantId, CacheTags.SalesReport),
            cancellationToken
        );

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}
