namespace KuyumSmart.Application.Common.Services;

/// <summary>
/// Orchestrates S3 image deletion with automatic retry queue for failures.
/// Use for fire-and-forget cleanup after DB transaction is committed.
/// </summary>
/// <remarks>
/// <para><b>NOT for user-facing operations</b> — use <see cref="IS3ImageService.DeleteProductImagesAsync"/>
/// directly when the caller needs to react to partial failures (e.g., UpdateProduct).</para>
/// <para><b>Pattern:</b> DB commit first → call this → failures queued for background retry.</para>
/// </remarks>
internal sealed partial class ImageCleanupOrchestrator(
    IS3ImageService s3Service,
    IApplicationDbContext context,
    ILogger<ImageCleanupOrchestrator> logger
)
{
    public async Task DeleteAndQueueFailuresAsync(
        List<string> imageKeys,
        string operationContext,
        CancellationToken cancellationToken
    )
    {
        if (imageKeys.Count == 0)
            return;

        try
        {
            var batchResult = await s3Service.DeleteProductImagesAsync(imageKeys);

            if (batchResult.IsSuccess)
            {
                if (batchResult.Value.SuccessfulKeys.Count > 0)
                {
                    LogImagesDeleted(operationContext, batchResult.Value.SuccessfulKeys.Count);
                }

                if (batchResult.Value.FailedKeys.Count > 0)
                {
                    var failedKeys = batchResult.Value.FailedKeys;
                    await QueueForRetryAsync(failedKeys);

                    LogImagesDeletionPartiallyFailed(operationContext, failedKeys.Count, imageKeys.Count);
                }
            }
            else
            {
                LogS3BatchDeleteFailed(operationContext, batchResult.Error.DeveloperMessage, imageKeys.Count);

                await QueueForRetryAsync([
                    .. imageKeys.Select(key => new S3DeleteError
                    {
                        ImageKey = key,
                        ErrorCode = "BatchOperationFailed",
                        ErrorMessage = batchResult.Error.DeveloperMessage,
                    }),
                ]);
            }
        }
        catch (Exception ex)
        {
            // Post-commit cleanup is best-effort. The DB transaction already succeeded —
            // images become orphaned S3 objects (storage cost only, no data integrity risk).
            // A future reconciliation job can detect and clean these.
            LogS3CleanupException(ex, operationContext, imageKeys.Count);
        }
    }

    private async Task QueueForRetryAsync(List<S3DeleteError> failures)
    {
        var orphanedImages = failures
            .Select(f => new OrphanedS3Image
            {
                ImageKey = f.ImageKey,
                ProductId = ExtractProductIdFromKey(f.ImageKey),
                ErrorCode = f.ErrorCode,
                ErrorMessage = f.ErrorMessage,
                RetryCount = 0,
                IsProcessed = false,
            })
            .ToList();

        context.OrphanedS3Images.AddRange(orphanedImages);
        await context.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Extracts product ID from S3 key path: "product-images/{tenantId}/{productId}/{imageId}".
    /// Returns 0 if the key doesn't match the expected format.
    /// </summary>
    private static int ExtractProductIdFromKey(string imageKey)
    {
        var segments = imageKey.Split('/');
        return segments.Length >= 4 && int.TryParse(segments[2], out var productId) ? productId : 0;
    }

    [LoggerMessage(LogLevel.Information, "{Context}: deleted {Count} images from S3")]
    private partial void LogImagesDeleted(string context, int count);

    [LoggerMessage(
        LogLevel.Warning,
        "{Context}: {FailedCount}/{TotalCount} images failed S3 deletion. Queued for retry."
    )]
    private partial void LogImagesDeletionPartiallyFailed(string context, int failedCount, int totalCount);

    [LoggerMessage(LogLevel.Error, "{Context}: S3 batch delete failed: {Error}. Queuing all {Count} images for retry.")]
    private partial void LogS3BatchDeleteFailed(string context, string error, int count);

    [LoggerMessage(LogLevel.Error, "{Context}: S3 cleanup failed for {Count} images. Images may be orphaned.")]
    private partial void LogS3CleanupException(Exception exception, string context, int count);
}
