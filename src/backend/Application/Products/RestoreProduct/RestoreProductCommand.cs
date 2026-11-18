using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.RestoreProduct;

/// <summary>
/// Command to restore a product from trash (Deleted state) back to active inventory.
/// </summary>
/// <remarks>
/// <para>
/// <b>Restore Conditions:</b>
/// - Product must be in Deleted state (State=Deleted, IsDeleted=false)
/// - Must be within 30-day retention period
/// - Cannot restore already soft-deleted products (IsDeleted=true)
/// </para>
/// <para>
/// <b>Restore Actions:</b>
/// - Sets State = Draft (user can activate when ready)
/// - Clears TrashedAt
/// - Images remain in S3 (already preserved)
/// </para>
/// </remarks>
public sealed record RestoreProductCommand(int Id) : ICommand, ITenantScoped, IOpenToSuperAdmin;

internal sealed class RestoreProductCommandHandler(
    IApplicationDbContext context,
    ICacheService cacheService,
    TimeProvider timeProvider
) : ICommandHandler<RestoreProductCommand>
{
    public async Task<Result> Handle(RestoreProductCommand request, CancellationToken cancellationToken)
    {
        // The id is the boundary: a tenant finds its own piece through the tenant filter, the platform any tenant's.
        var product = await context
            .Products.WithinScope()
            .Where(p => p.Id == request.Id && p.State == ProductState.Deleted)
            .FirstOrDefaultAsync(cancellationToken);

        // Single error: Product not found in trash (covers all error cases)
        if (product is null)
        {
            return Result.Failure(ProductErrors.RestoreNotInTrash(request.Id));
        }

        // Check 30-day retention period using TrashedAt (not DeletedAt)
        // TrashedAt = when moved to trash, DeletedAt = when permanently deleted
        if (product.TrashedAt.HasValue)
        {
            var retentionPeriod = TimeSpan.FromDays(30);
            var trashedAge = timeProvider.GetUtcNow() - product.TrashedAt.Value;

            if (trashedAge > retentionPeriod)
            {
                return Result.Failure(ProductErrors.RestorePeriodExpired(request.Id));
            }
        }

        // Restore: Set to Draft so user can review before activating
        product.State = ProductState.Draft;
        product.TrashedAt = null;

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Restored or purged from another screen at once, and this one lost the race. Retry, do not merge.
            return Result.Failure(ProductErrors.StateChanged);
        }

        // Invalidate the product's tenant cache directly using product.TenantId. CacheInvalidationBehaviour is
        // NOT used here because it prefixes the tags with the data scope's tenant, and a SuperAdmin restores
        // in the platform scope, which names none, so the behaviour would skip the invalidation.
        await cacheService.RemoveByTagAsync(
            CacheTags.ForTenant(product.TenantId, CacheTags.TenantReport),
            cancellationToken
        );

        return Result.Success();
    }
}
