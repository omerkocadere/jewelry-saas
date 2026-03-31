using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.PermanentDeleteProduct;

/// <summary>
/// Command to permanently delete a product from trash.
/// </summary>
/// <remarks>
/// <para>
/// <b>HARD DELETE:</b>
/// - Removes the product and its images from the database
/// - Deletes all images from S3 storage (failures queued for background retry)
/// - Cannot be undone
/// </para>
/// </remarks>
public sealed record PermanentDeleteProductCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class PermanentDeleteProductCommandHandler(
    IApplicationDbContext context,
    ImageCleanupOrchestrator imageCleanup
) : ICommandHandler<PermanentDeleteProductCommand>
{
    public async Task<Result> Handle(PermanentDeleteProductCommand request, CancellationToken cancellationToken)
    {
        // Query only products in Deleted state - global filters ensure tenant isolation
        var product = await context
            .Products.Include(p => p.Images)
            .Where(p => p.Id == request.Id && p.State == ProductState.Deleted)
            .FirstOrDefaultAsync(cancellationToken);

        // Single error: Product not found in trash (covers all error cases)
        if (product is null)
        {
            return Result.Failure(ProductErrors.PermanentDeleteNotInTrash(request.Id));
        }

        // Capture image keys before clearing collection
        var imageKeys = product.Images.Select(i => i.ImageKey).ToList();

        // Clear images collection (will be cascade deleted by EF Core)
        product.Images.Clear();

        context.Products.Remove(product);

        // Commit transaction FIRST - if this fails, S3 remains untouched
        await context.SaveChangesAsync(cancellationToken);

        // Delete images from S3 AFTER successful DB transaction
        await imageCleanup.DeleteAndQueueFailuresAsync(
            imageKeys,
            $"PermanentDelete ProductId={request.Id}",
            cancellationToken
        );

        return Result.Success();
    }
}
