using Amazon.S3;
using Amazon.S3.Model;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace KuyumSmart.Infrastructure.Services.S3;

/// <summary>
/// Manages product images in AWS S3: validates, resizes to 4 variants (max 100 / 400 / 800px longest-side + original),
/// strips EXIF, converts to JPEG, uploads in parallel, and returns the key prefix.
/// Aspect ratio is always preserved — no cropping or padding.
/// Key pattern: <c>product-images/{tenantId}/{productId}/{imageId}_{size}.jpg</c>
/// </summary>
public partial class S3ImageService(
    IAmazonS3 s3Client,
    IOptions<AwsOptions> awsOptions,
    IOptions<ImageOptions> imageOptions,
    ILogger<S3ImageService> logger
) : IS3ImageService
{
    private readonly IAmazonS3 s3Client = s3Client;
    private readonly AwsOptions awsOptions = awsOptions.Value;
    private readonly ImageOptions imageOptions = imageOptions.Value;
    private readonly ILogger<S3ImageService> logger = logger;

    // Image size constants (in pixels)
    private const int SmallSize = 100;
    private const int MediumSize = 400;
    private const int LargeSize = 800;

    /// <inheritdoc />
    public async Task<Result<string>> UploadProductImageAsync(
        int tenantId,
        int productId,
        Stream imageStream,
        string fileName
    )
    {
        try
        {
            // 0. Reject non-seekable streams early — Length and Position.Reset are required below.
            if (!imageStream.CanSeek)
                return Result.Failure<string>(S3ImageErrors.NonSeekableStream);

            // 1. Validate file size
            if (imageStream.Length > imageOptions.MaxFileSizeBytes)
            {
                return Result.Failure<string>(S3ImageErrors.FileTooLarge(imageOptions.MaxFileSizeBytes / 1024 / 1024));
            }

            // 1a. Fast-fail format check via stream header signatures.
            // DetectFormatAsync reads only the first few bytes to identify the image format,
            // rejecting non-image files cheaply before the expensive full LoadAsync decoding.
            // Note: This does NOT protect against polyglot files with valid magic bytes.
            var format = await Image.DetectFormatAsync(imageStream);
            imageStream.Position = 0; // DetectFormatAsync advances the stream; reset for LoadAsync
            if (format is not (JpegFormat or PngFormat or WebpFormat))
                return Result.Failure<string>(S3ImageErrors.InvalidFormat);

            // 2. Generate unique image ID
            var imageId = Guid.NewGuid().ToString("N");

            // 3. Load and validate image
            using var image = await Image.LoadAsync(imageStream);

            if (image.Width < imageOptions.MinResolution || image.Height < imageOptions.MinResolution)
            {
                return Result.Failure<string>(S3ImageErrors.ResolutionTooLow(imageOptions.MinResolution));
            }

            if (image.Width > imageOptions.MaxResolution || image.Height > imageOptions.MaxResolution)
            {
                return Result.Failure<string>(S3ImageErrors.ResolutionTooHigh(imageOptions.MaxResolution));
            }

            // 4. Strip all embedded metadata (privacy: removes GPS, camera info, author data, IPTC copyright fields; also reduces file size)
            image.Metadata.ExifProfile = null;
            image.Metadata.XmpProfile = null;
            image.Metadata.IccProfile = null;
            image.Metadata.IptcProfile = null;

            // 5. Generate S3 key prefix
            var keyPrefix = $"product-images/{tenantId}/{productId}/{imageId}";

            // 6. Create thumbnails and upload in parallel
            List<Task<Result>> uploadTasks =
            [
                UploadThumbnailAsync(image.Clone(_ => { }), keyPrefix, "small", SmallSize),
                UploadThumbnailAsync(image.Clone(_ => { }), keyPrefix, "medium", MediumSize),
                UploadThumbnailAsync(image.Clone(_ => { }), keyPrefix, "large", LargeSize),
                UploadOriginalAsync(image, keyPrefix),
            ];

            var results = await Task.WhenAll(uploadTasks);

            // 7. Check for upload failures
            var failures = results.Where(r => r.IsFailure).ToList();
            if (failures.Count != 0)
            {
                // Rollback: Delete successfully uploaded files.
                // Log rollback failure separately to surface orphaned objects for reconciliation.
                var rollbackResult = await DeleteProductImagesAsync([keyPrefix]);
                if (rollbackResult.IsFailure)
                {
                    LogS3RollbackFailed(keyPrefix, rollbackResult.Error.DeveloperMessage);
                }

                var firstError = failures[0].Error;
                LogS3UploadFailed(keyPrefix, firstError.DeveloperMessage);
                return Result.Failure<string>(firstError);
            }

            LogS3UploadSucceeded(productId, keyPrefix);

            // 8. Return key prefix (without size suffix)
            return Result.Success(keyPrefix);
        }
        catch (UnknownImageFormatException)
        {
            return Result.Failure<string>(S3ImageErrors.InvalidFormat);
        }
        catch (Exception ex)
        {
            LogImageProcessingFailed(ex, productId);
            return Result.Failure<string>(S3ImageErrors.ProcessingFailed);
        }
    }

    /// <summary>
    /// AWS DeleteObjects API hard limit: 1000 objects per request.
    /// With 4 size variants per image key, 250 keys = 1000 S3 objects per chunk.
    /// </summary>
    private const int MaxImageKeysPerChunk = 250;

    /// <inheritdoc />
    public async Task<Result<S3BatchDeleteResult>> DeleteProductImagesAsync(List<string> imageKeys)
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
            // Each image key expands to 4 S3 objects (small, medium, large, original),
            // so 250 keys × 4 = 1000 objects per request — exactly at the limit.
            foreach (var chunk in imageKeys.Chunk(MaxImageKeysPerChunk))
            {
                var chunkResult = await DeleteImageKeyChunkAsync(chunk);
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
            return Result.Failure<S3BatchDeleteResult>(S3ImageErrors.DeletionFailed);
        }
    }

    /// <summary>
    /// Deletes a single chunk of image keys (max <see cref="MaxImageKeysPerChunk"/>) via one S3 DeleteObjects call.
    /// </summary>
    private async Task<S3BatchDeleteResult> DeleteImageKeyChunkAsync(string[] imageKeys)
    {
        // Generate S3 keys for all 4 sizes (small, medium, large, original)
        var allS3Keys = new List<KeyVersion>(imageKeys.Length * 4);
        foreach (var key in imageKeys)
        {
            allS3Keys.Add(new KeyVersion { Key = $"{key}_small.jpg" });
            allS3Keys.Add(new KeyVersion { Key = $"{key}_medium.jpg" });
            allS3Keys.Add(new KeyVersion { Key = $"{key}_large.jpg" });
            allS3Keys.Add(new KeyVersion { Key = $"{key}_original.jpg" });
        }

        var deleteRequest = new DeleteObjectsRequest
        {
            BucketName = awsOptions.S3.BucketName,
            Objects = allS3Keys,
            Quiet = false, // Return both deleted and error objects
        };

        var response = await s3Client.DeleteObjectsAsync(deleteRequest);

        // Track successful deletions
        var successfulS3Keys = response.DeletedObjects.Select(d => d.Key).ToHashSet();

        // Check each image: all 4 sizes must be deleted successfully
        var successfulKeys = imageKeys
            .Where(imageKey =>
                successfulS3Keys.Contains($"{imageKey}_small.jpg")
                && successfulS3Keys.Contains($"{imageKey}_medium.jpg")
                && successfulS3Keys.Contains($"{imageKey}_large.jpg")
                && successfulS3Keys.Contains($"{imageKey}_original.jpg")
            )
            .ToList();

        // Track failed deletions (handle null DeleteErrors when all succeed)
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
    /// Example: "product-images/5/123/abc_small.jpg" → "product-images/5/123/abc"
    /// </summary>
    private static string ExtractImageKeyFromS3Key(string s3Key)
    {
        var lastUnderscore = s3Key.LastIndexOf('_');
        return lastUnderscore > 0 ? s3Key[..lastUnderscore] : s3Key;
    }

    /// <inheritdoc />
    public ProductImageUrls GetImageUrls(string imageKey)
    {
        var region = awsOptions.Region;
        var bucket = awsOptions.S3.BucketName;

        // AWS virtual-hosted-style URLs (path-style is deprecated since September 2020).
        var baseUrl = $"https://{bucket}.s3.{region}.amazonaws.com/{imageKey}";

        return new ProductImageUrls
        {
            Small = $"{baseUrl}_small.jpg",
            Medium = $"{baseUrl}_medium.jpg",
            Large = $"{baseUrl}_large.jpg",
            Original = $"{baseUrl}_original.jpg",
        };
    }

    /// <summary>Resizes <paramref name="image"/> so its longest side fits within <paramref name="targetSize"/>px (aspect ratio preserved, no cropping) and uploads as JPEG to S3.</summary>
    private async Task<Result> UploadThumbnailAsync(Image image, string keyPrefix, string sizeName, int targetSize)
    {
        using var _ = image;

        // Resize so the longest side fits within targetSize px.
        // ResizeMode.Max preserves the original aspect ratio — no cropping, no padding.
        // e.g. a 1000×600 image resized to max 100 → output is 100×60, not 100×100.
        image.Mutate(x => x.Resize(new ResizeOptions { Size = new(targetSize, targetSize), Mode = ResizeMode.Max }));

        // Convert to JPEG and upload
        using var ms = new MemoryStream();
        await image.SaveAsJpegAsync(ms, new JpegEncoder { Quality = 92 });
        ms.Position = 0;

        var key = $"{keyPrefix}_{sizeName}.jpg";
        return await UploadToS3Async(key, ms);
    }

    /// <summary>Converts <paramref name="image"/> to JPEG at original resolution and uploads to S3.</summary>
    private async Task<Result> UploadOriginalAsync(Image image, string keyPrefix)
    {
        // Convert to JPEG (original resolution)
        using var ms = new MemoryStream();
        await image.SaveAsJpegAsync(ms, new JpegEncoder { Quality = 92 });
        ms.Position = 0;

        var key = $"{keyPrefix}_original.jpg";
        return await UploadToS3Async(key, ms);
    }

    /// <summary>PutObject to S3 for <paramref name="key"/>; returns Failure on exception.</summary>
    private async Task<Result> UploadToS3Async(string key, Stream stream)
    {
        try
        {
            PutObjectRequest request = new()
            {
                BucketName = awsOptions.S3.BucketName,
                Key = key,
                InputStream = stream,
                ContentType = "image/jpeg",
            };

            await s3Client.PutObjectAsync(request);

            return Result.Success();
        }
        catch (Exception ex)
        {
            LogUploadToS3Failed(ex, key);
            return Result.Failure(S3ImageErrors.UploadFailed);
        }
    }

    [LoggerMessage(
        LogLevel.Error,
        "S3 rollback deletion failed for {KeyPrefix}: {Error}. Orphaned objects may remain."
    )]
    private partial void LogS3RollbackFailed(string keyPrefix, string error);

    [LoggerMessage(LogLevel.Error, "S3 upload failed for {KeyPrefix}: {Error}")]
    private partial void LogS3UploadFailed(string keyPrefix, string error);

    [LoggerMessage(
        LogLevel.Information,
        "Successfully uploaded 4 image sizes for product {ProductId}, key: {KeyPrefix}"
    )]
    private partial void LogS3UploadSucceeded(int productId, string keyPrefix);

    [LoggerMessage(LogLevel.Error, "Image processing failed for product {ProductId}")]
    private partial void LogImageProcessingFailed(Exception exception, int productId);

    [LoggerMessage(LogLevel.Error, "S3 batch delete failed for {Count} images")]
    private partial void LogS3BatchDeleteException(Exception exception, int count);

    [LoggerMessage(LogLevel.Error, "Failed to upload {Key} to S3")]
    private partial void LogUploadToS3Failed(Exception exception, string key);
}
