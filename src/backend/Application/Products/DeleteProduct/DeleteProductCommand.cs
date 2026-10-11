using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.DeleteProduct;

/// <summary>
/// Command to soft delete a product.
/// </summary>
/// <remarks>
/// <para>
/// <b>Soft Delete Behavior:</b>
/// - Sets IsDeleted = true, DeletedAt = DateTime.UtcNow
/// - Sets State = Archived automatically
/// - Images remain in S3 for recovery
/// - Product can be restored within 30 days (future feature)
/// - Permanent deletion happens after 30 days via background job
/// </para>
/// </remarks>
public sealed record DeleteProductCommand(int Id) : ICommand, ITenantScoped, IOpenToSuperAdmin;

internal sealed class DeleteProductCommandHandler(
    IApplicationDbContext context,
    ICacheService cacheService,
    TimeProvider timeProvider
) : ICommandHandler<DeleteProductCommand>
{
    public async Task<Result> Handle(DeleteProductCommand request, CancellationToken cancellationToken)
    {
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(ProductErrors.NotFound(request.Id));
        }

        // Move to trash (Deleted state) - NOT yet soft deleted
        // IsDeleted remains false so user can restore within 30 days
        product.State = ProductState.Deleted;
        product.TrashedAt = timeProvider.GetUtcNow(); // Track when moved to trash for 30-day retention

        // DO NOT call Remove() - we want to keep it queryable for trash view
        // SoftDeleteInterceptor will set IsDeleted=true only when we do permanent delete

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The piece changed state under this write — sold at a till, most likely. Retry, do not merge.
            return Result.Failure(ProductErrors.StateChanged);
        }

        // Invalidated by the product's own tenant, not through ICacheInvalidating: that behaviour takes
        // the tenant from the caller, which a shopless SuperAdmin does not have, and skips the work.
        await cacheService.RemoveByTagAsync(
            CacheTags.ForTenant(product.TenantId, CacheTags.TenantReport),
            cancellationToken
        );

        return Result.Success();
    }
}
