using KuyumSmart.Application.Common.Services;
using KuyumSmart.Application.Products.BulkPermanentDelete;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.EmptyTrash;

public sealed record EmptyTrashCommand(int? StoreId = null, int? TenantId = null)
    : ICommand<BulkDeleteResultDto>,
        ITenantScoped;

internal sealed class EmptyTrashCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    ICacheService cacheService,
    ImageCleanupOrchestrator imageCleanup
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

        // Collect ALL image keys before removing images
        var allImageKeys = products.SelectMany(p => p.Images.Select(i => i.ImageKey)).ToList();

        // Explicitly remove images so EF marks them EntityState.Deleted (hard delete).
        // Calling product.Images.Clear() would sever the navigation and cause EF to attempt
        // ClientSetNull on the non-nullable ProductId FK, throwing InvalidOperationException.
        var allImages = products.SelectMany(p => p.Images).ToList();
        context.ProductImages.RemoveRange(allImages);

        context.Products.RemoveRange(products);

        // Commit DB transaction FIRST
        await context.SaveChangesAsync(cancellationToken);

        // Delete images from S3 AFTER successful DB transaction
        await imageCleanup.DeleteAndQueueFailuresAsync(allImageKeys, "EmptyTrash", cancellationToken);

        // Always derive the tenant ID to invalidate from the authenticated identity, not the
        // request body, to prevent a TenantAdmin from supplying a foreign TenantId and
        // disrupting another tenant's cache. For SuperAdmin the guard above ensures HasValue.
        var targetTenantId = currentUser.IsSuperAdmin ? request.TenantId!.Value : currentUser.TenantId!.Value;
        await cacheService.RemoveByTagAsync(
            CacheTags.ForTenant(targetTenantId, CacheTags.TenantReport),
            cancellationToken
        );

        return Result.Success(new BulkDeleteResultDto(products.Count));
    }
}
