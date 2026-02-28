using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.PermanentDeleteProduct;

/// <summary>
/// Command to permanently soft-delete a product from trash.
/// </summary>
/// <remarks>
/// <para>
/// <b>CRITICAL: This is SOFT DELETE, NOT Hard Delete!</b>
/// - Sets IsDeleted = true (hidden by global query filter)
/// - Deletes all images from S3 storage
/// - Product remains in database for audit trail
/// - Cannot be undone - images are permanently removed
/// </para>
/// <para>
/// <b>Use Cases:</b>
/// - User confirms permanent deletion from trash
/// - Background job auto-deletes after 30 days
/// - Cleanup operation for data retention policy
/// </para>
/// </remarks>
public sealed record PermanentDeleteProductCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class PermanentDeleteProductCommandHandler(
    IApplicationDbContext context,
    IS3ImageService s3Service,
    ILogger<PermanentDeleteProductCommandHandler> logger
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

        // Delete images from S3 AFTER successful DB transaction (batch delete)
        if (imageKeys.Count > 0)
        {
            var batchResult = await s3Service.DeleteProductImagesAsync(imageKeys);

            if (batchResult.IsSuccess)
            {
                // Log successful deletions
                if (batchResult.Value.SuccessfulKeys.Count > 0)
                {
                    logger.LogInformation(
                        "Deleted {Count} images from S3 for product {ProductId}",
                        batchResult.Value.SuccessfulKeys.Count,
                        request.Id
                    );
                }

                // Add failed deletions to retry queue with error details
                if (batchResult.Value.FailedKeys.Count > 0)
                {
                    var failedKeys = batchResult.Value.FailedKeys;
                    await AddToRetryQueueAsync(
                        failedKeys.Select(e => e.ImageKey),
                        request.Id,
                        failedKeys[0].ErrorCode,
                        failedKeys[0].ErrorMessage,
                        cancellationToken
                    );

                    logger.LogWarning(
                        "Failed to delete {Count}/{Total} images for product {ProductId}. Added to retry queue.",
                        batchResult.Value.FailedKeys.Count,
                        imageKeys.Count,
                        request.Id
                    );
                }
            }
            else
            {
                // Batch operation itself failed (network error, etc)
                logger.LogError(
                    "Batch delete failed for product {ProductId}: {Error}. Adding all {Count} images to retry queue.",
                    request.Id,
                    batchResult.Error.DeveloperMessage,
                    imageKeys.Count
                );

                await AddToRetryQueueAsync(
                    imageKeys,
                    request.Id,
                    "BatchOperationFailed",
                    batchResult.Error.DeveloperMessage,
                    cancellationToken
                );
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// Adds failed S3 deletions to the retry queue for background processing.
    /// </summary>
    private async Task AddToRetryQueueAsync(
        IEnumerable<string> imageKeys,
        int productId,
        string errorCode,
        string errorMessage,
        CancellationToken cancellationToken = default
    )
    {
        var orphanedImages = imageKeys
            .Select(key => new OrphanedS3Image
            {
                ImageKey = key,
                ProductId = productId,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                RetryCount = 0,
                IsProcessed = false,
            })
            .ToList();

        context.OrphanedS3Images.AddRange(orphanedImages);
        await context.SaveChangesAsync(cancellationToken);
    }
}
