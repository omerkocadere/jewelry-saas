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
public sealed record DeleteProductCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class DeleteProductCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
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

        // StockOfficer can only delete products in their own store.
        if (currentUser.IsStockOfficer && product.StoreId != currentUser.StoreId)
            return Result.Failure(ProductErrors.StoreForbidden);

        // Move to trash (Deleted state) - NOT yet soft deleted
        // IsDeleted remains false so user can restore within 30 days
        product.State = ProductState.Deleted;
        product.TrashedAt = timeProvider.GetUtcNow(); // Track when moved to trash for 30-day retention

        // DO NOT call Remove() - we want to keep it queryable for trash view
        // SoftDeleteInterceptor will set IsDeleted=true only when we do permanent delete

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
