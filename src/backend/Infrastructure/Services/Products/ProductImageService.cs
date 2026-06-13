using Amazon.S3;
using Amazon.S3.Model;
using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.Products;

/// <summary>
/// Manages product images in AWS S3: validates, encodes 3 WebP lossy Q80 thumbnails (100 / 400 / 800px
/// longest-side) + 1 WebP lossy Q90 source (max 2000px longest-side) sequentially, strips EXIF, uploads all
/// 4 variants in parallel, and returns the key prefix. Aspect ratio is always preserved — no cropping or
/// padding. Display URLs are produced separately by <see cref="ICloudFrontSigningService"/>; this service
/// only writes and deletes.
/// Thumbnail pattern: <c>{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp</c>
/// Source pattern:    <c>{prefix}/{tenantId}/{productId}/{imageId}_source.webp</c>
/// The prefix is configurable via <c>AWS:S3:ImageKeyPrefix</c> (default: "product-images").
/// </summary>
public partial class ProductImageService(
    IAmazonS3 s3Client,
    IOptions<AwsOptions> awsOptions,
    IOptions<ImageOptions> imageOptions,
    ILogger<ProductImageService> logger
) : IProductImageService
{
    private readonly IAmazonS3 s3Client = s3Client;
    private readonly AwsOptions awsOptions = awsOptions.Value;
    private readonly ImageOptions imageOptions = imageOptions.Value;

    // Thumbnail longest-side targets (pixels). The source cap is the shared WebpEncoding.SourceMaxDimension.
    private const int SmallSize = 100;
    private const int MediumSize = 400;
    private const int LargeSize = 800;

    /// <inheritdoc />
    public async Task<Result<string>> UploadProductImageAsync(
        int tenantId,
        int productId,
        Stream imageStream,
        string fileName,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            // 1. Validate format, size and dimensions (header-only; no pixel decode). Leaves stream at 0.
            var validationError = await ImageDecoder.ValidateAsync(imageStream, imageOptions);
            if (validationError is not null)
                return Result.Failure<string>(validationError);

            // 2. Generate unique image ID.
            var imageId = Guid.NewGuid().ToString("N");

            // 3. Full decode — format, resolution and frame count already validated above.
            using var image = await Image.LoadAsync(ImageDecoder.DecodeOptions, imageStream, cancellationToken);

            // 4. Apply EXIF orientation to pixel data, then strip all embedded metadata. Order matters.
            ImageDecoder.NormalizeInPlace(image);

            // 5. Generate S3 key prefix.
            var keyPrefix = $"{awsOptions.S3.ImageKeyPrefix}/{tenantId}/{productId}/{imageId}";

            // 6. Encode variants one by one so we don't keep multiple full-size clones alive at once.
            //    Source matches the frontend pre-compression quality (Q90) — near-lossless re-encode.
            using var smallStream = await WebpEncoding.EncodeResizedAsync(
                image,
                SmallSize,
                WebpEncoding.ThumbnailQuality,
                cancellationToken
            );
            using var mediumStream = await WebpEncoding.EncodeResizedAsync(
                image,
                MediumSize,
                WebpEncoding.ThumbnailQuality,
                cancellationToken
            );
            using var largeStream = await WebpEncoding.EncodeResizedAsync(
                image,
                LargeSize,
                WebpEncoding.ThumbnailQuality,
                cancellationToken
            );
            using var sourceStream = await WebpEncoding.EncodeResizedAsync(
                image,
                WebpEncoding.SourceMaxDimension,
                WebpEncoding.SourceQuality,
                cancellationToken
            );

            // 7. Upload all 4 variants in parallel after encoding finishes.
            Task<Result>[] uploadTasks =
            [
                UploadToS3Async($"{keyPrefix}_small.webp", smallStream, cancellationToken),
                UploadToS3Async($"{keyPrefix}_medium.webp", mediumStream, cancellationToken),
                UploadToS3Async($"{keyPrefix}_large.webp", largeStream, cancellationToken),
                UploadToS3Async($"{keyPrefix}_source.webp", sourceStream, cancellationToken),
            ];

            Result[] results = await Task.WhenAll(uploadTasks);

            // 8. Check for upload failures.
            var failures = results.Where(r => r.IsFailure).ToList();
            if (failures.Count != 0)
            {
                // Rollback: delete successfully uploaded files.
                // Log rollback failure separately to surface orphaned objects for reconciliation.
                var rollbackResult = await DeleteProductImagesAsync([keyPrefix], cancellationToken);
                if (rollbackResult.IsFailure)
                {
                    LogS3RollbackFailed(keyPrefix, rollbackResult.Error.DeveloperMessage);
                }

                var firstError = failures[0].Error;
                LogS3UploadFailed(LogCodes.S3UploadFail, keyPrefix, firstError.DeveloperMessage);
                return Result.Failure<string>(firstError);
            }

            LogS3UploadSucceeded(LogCodes.S3UploadOk, productId, keyPrefix);
            KuyumSmartTelemetry.Metrics.ImagesUploaded.Add(
                1,
                new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, tenantId)
            );

            // 9. Return key prefix (without size suffix).
            return Result.Success(keyPrefix);
        }
        catch (UnknownImageFormatException)
        {
            return Result.Failure<string>(ImageErrors.InvalidFormat);
        }
        catch (Exception ex)
        {
            LogImageProcessingFailed(ex, productId);
            return Result.Failure<string>(ImageErrors.ProcessingFailed);
        }
    }

    /// <summary>
    /// AWS DeleteObjects API hard limit: 1000 objects per request.
    /// With 4 size variants per image key, 250 keys = 1000 S3 objects per chunk.
    /// </summary>
    private const int MaxImageKeysPerChunk = 250;

    /// <inheritdoc />
    public async Task<Result<S3BatchDeleteResult>> DeleteProductImagesAsync(
        List<string> imageKeys,
        CancellationToken cancellationToken = default
    )
    {
        if (imageKeys.Count == 0)
        {
            return Result.Success(new S3BatchDeleteResult { SuccessfulKeys = [], FailedKeys = [] });
        }

        try
        {
            var allSuccessfulKeys = new List<string>();
            var allFailedKeys = new List<S3DeleteError>();

            // Chunk image keys to stay within the AWS DeleteObjects 1000-object limit.
            // Each image key expands to 4 S3 objects (small, medium, large, source),
            // so 250 keys × 4 = 1000 objects per request — exactly at the limit.
            foreach (var chunk in imageKeys.Chunk(MaxImageKeysPerChunk))
            {
                var chunkResult = await DeleteImageKeyChunkAsync(chunk, cancellationToken);
                allSuccessfulKeys.AddRange(chunkResult.SuccessfulKeys);
                allFailedKeys.AddRange(chunkResult.FailedKeys);
            }

            return Result.Success(
                new S3BatchDeleteResult { SuccessfulKeys = allSuccessfulKeys, FailedKeys = allFailedKeys }
            );
        }
        catch (Exception ex)
        {
            LogS3BatchDeleteException(ex, imageKeys.Count);
            return Result.Failure<S3BatchDeleteResult>(ImageErrors.DeletionFailed);
        }
    }

    /// <summary>
    /// Deletes a single chunk of image keys (max <see cref="MaxImageKeysPerChunk"/>) via one S3 DeleteObjects call.
    /// </summary>
    private async Task<S3BatchDeleteResult> DeleteImageKeyChunkAsync(
        string[] imageKeys,
        CancellationToken cancellationToken
    )
    {
        // Generate S3 keys for all 4 variants (small, medium, large thumbnails + source).
        var allS3Keys = new List<KeyVersion>(imageKeys.Length * 4);
        foreach (var key in imageKeys)
        {
            allS3Keys.Add(new KeyVersion { Key = $"{key}_small.webp" });
            allS3Keys.Add(new KeyVersion { Key = $"{key}_medium.webp" });
            allS3Keys.Add(new KeyVersion { Key = $"{key}_large.webp" });
            allS3Keys.Add(new KeyVersion { Key = $"{key}_source.webp" });
        }

        var deleteRequest = new DeleteObjectsRequest
        {
            BucketName = awsOptions.S3.BucketName,
            Objects = allS3Keys,
            Quiet = false, // Return both deleted and error objects
        };

        var response = await s3Client.DeleteObjectsAsync(deleteRequest, cancellationToken);

        // Track successful deletions.
        var successfulS3Keys = response.DeletedObjects.Select(d => d.Key).ToHashSet();

        // An image counts as deleted only when all 4 of its variants were removed.
        var successfulKeys = imageKeys
            .Where(imageKey =>
                successfulS3Keys.Contains($"{imageKey}_small.webp")
                && successfulS3Keys.Contains($"{imageKey}_medium.webp")
                && successfulS3Keys.Contains($"{imageKey}_large.webp")
                && successfulS3Keys.Contains($"{imageKey}_source.webp")
            )
            .ToList();

        // Track failed deletions (handle null DeleteErrors when all succeed).
        var failedKeys = (response.DeleteErrors ?? [])
            .Select(error => new S3DeleteError
            {
                ImageKey = ExtractImageKeyFromS3Key(error.Key),
                ErrorCode = error.Code,
                ErrorMessage = error.Message,
            })
            .DistinctBy(e => e.ImageKey)
            .ToList();

        return new S3BatchDeleteResult { SuccessfulKeys = successfulKeys, FailedKeys = failedKeys };
    }

    /// <summary>
    /// Extracts image key prefix from S3 object key.
    /// Example: "product-images/5/123/abc_small.webp" → "product-images/5/123/abc"
    /// (works for any configured key prefix)
    /// </summary>
    private static string ExtractImageKeyFromS3Key(string s3Key)
    {
        var lastUnderscore = s3Key.LastIndexOf('_');
        return lastUnderscore > 0 ? s3Key[..lastUnderscore] : s3Key;
    }

    /// <summary>PutObject to S3 for <paramref name="key"/>; all generated variants are stored as WebP.</summary>
    private async Task<Result> UploadToS3Async(string key, Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            PutObjectRequest request = new()
            {
                BucketName = awsOptions.S3.BucketName,
                Key = key,
                InputStream = stream,
                ContentType = "image/webp",
            };

            await s3Client.PutObjectAsync(request, cancellationToken);

            return Result.Success();
        }
        catch (Exception ex)
        {
            LogUploadToS3Failed(ex, key);
            return Result.Failure(ImageErrors.UploadFailed);
        }
    }

    [LoggerMessage(
        LogLevel.Error,
        "S3 rollback deletion failed for {KeyPrefix}: {Error}. Orphaned objects may remain."
    )]
    private partial void LogS3RollbackFailed(string keyPrefix, string error);

    [LoggerMessage(LogLevel.Error, "S3 upload failed [{LogCode}] for {KeyPrefix}: {Error}")]
    private partial void LogS3UploadFailed(string logCode, string keyPrefix, string error);

    [LoggerMessage(
        LogLevel.Information,
        "S3 upload succeeded [{LogCode}]: 4 image variants for product {ProductId}, key: {KeyPrefix}"
    )]
    private partial void LogS3UploadSucceeded(string logCode, int productId, string keyPrefix);

    [LoggerMessage(LogLevel.Error, "Image processing failed for product {ProductId}")]
    private partial void LogImageProcessingFailed(Exception exception, int productId);

    [LoggerMessage(LogLevel.Error, "S3 batch delete failed for {Count} images")]
    private partial void LogS3BatchDeleteException(Exception exception, int count);

    [LoggerMessage(LogLevel.Error, "Failed to upload {Key} to S3")]
    private partial void LogUploadToS3Failed(Exception exception, string key);
}
