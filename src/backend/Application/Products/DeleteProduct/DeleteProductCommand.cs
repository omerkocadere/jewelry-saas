using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.DeleteProduct;

/// <summary>
/// Moves a product to the trash: <c>State = Deleted</c>, restorable for 30 days.
/// </summary>
/// <remarks>
/// <para>Not a soft delete: <c>IsDeleted</c> stays false so the trash can list and restore the piece, and
/// the images stay in storage. Only a permanent delete purges it.</para>
///
/// <para><b>The id is the boundary.</b> A shop finds its own pieces through the tenant filter; the platform
/// finds any shop's piece across shops.</para>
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
        var product = await (
            context.DataScope.IsPlatform ? context.Products.AcrossShops() : context.Products
        ).FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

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
