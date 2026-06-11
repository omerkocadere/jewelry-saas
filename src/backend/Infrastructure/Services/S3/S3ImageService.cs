using Amazon.S3;
using Amazon.S3.Model;
using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Infrastructure.Configuration;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace KuyumSmart.Infrastructure.Services.S3;

/// <summary>
/// Manages product images in AWS S3: validates, encodes 3 WebP lossy Q80 thumbnails (100 / 400 / 800px longest-side) + 1 WebP lossy Q90 source (max 2000px longest-side) sequentially,
/// strips EXIF, uploads all 4 variants in parallel, and returns the key prefix.
/// Aspect ratio is always preserved — no cropping or padding.
/// Thumbnail pattern: <c>{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp</c>
/// Source pattern:    <c>{prefix}/{tenantId}/{productId}/{imageId}_source.webp</c>
/// The prefix is configurable via <c>AWS:S3:ImageKeyPrefix</c> (default: "product-images").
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

    // Only JPEG, PNG, WebP registered — unknown formats are rejected at decoder level even if magic
    // bytes slip through. One allocation shared across all requests (Configuration is thread-safe).
    private static readonly SixLabors.ImageSharp.Configuration RestrictedConfig = new(
        new JpegConfigurationModule(),
        new PngConfigurationModule(),
        new WebpConfigurationModule()
    );

    // MaxFrames=1: prevents animated WebP/GIF frame floods that exhaust memory.
    // SkipMetadata=true: we strip all metadata anyway; no point loading it.
    private static readonly SixLabors.ImageSharp.Formats.DecoderOptions DecodeOptions = new()
    {
        Configuration = RestrictedConfig,
        MaxFrames = 1,
        SkipMetadata = true,
    };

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
            // Uses RestrictedConfig so only JPEG/PNG/WebP are "known" — two layers of rejection.
            // Note: This does NOT protect against polyglot files with valid magic bytes.
            var format = await Image.DetectFormatAsync(DecodeOptions, imageStream);
            imageStream.Position = 0; // DetectFormatAsync advances the stream; reset for IdentifyAsync
            if (format is not (JpegFormat or PngFormat or WebpFormat))
                return Result.Failure<string>(S3ImageErrors.InvalidFormat);

            // 1b. Cheap pre-decode dimension check — Identify reads only image headers, not pixel data.
            // Rejects out-of-range resolution before allocating pixel buffers
            // (e.g. 8000×8000 px JPEG would be ~244 MB decoded; we reject it for ~0 MB cost here).
            var info = await Image.IdentifyAsync(DecodeOptions, imageStream);
            imageStream.Position = 0; // Reset for LoadAsync below
            if (info is null)
                return Result.Failure<string>(S3ImageErrors.InvalidFormat);

            if (info.Width < imageOptions.MinResolution || info.Height < imageOptions.MinResolution)
                return Result.Failure<string>(S3ImageErrors.ResolutionTooLow(imageOptions.MinResolution));

            if (info.Width > imageOptions.MaxResolution || info.Height > imageOptions.MaxResolution)
                return Result.Failure<string>(S3ImageErrors.ResolutionTooHigh(imageOptions.MaxResolution));

            // 2. Generate unique image ID
            var imageId = Guid.NewGuid().ToString("N");

            // 3. Full decode — format, resolution and frame count already validated above.
            // DecodeOptions enforces MaxFrames=1 and SkipMetadata=true at the decoder level.
            using var image = await Image.LoadAsync(DecodeOptions, imageStream);

            // 4. Apply EXIF orientation to pixel data before stripping metadata.
            // Mobile cameras store images in the sensor's native orientation and encode the
            // correct viewing rotation in the EXIF Orientation tag. Without AutoOrient() the
            // rotation is baked into the metadata — stripping EXIF first discards it, causing
            // the stored image to appear 90° (or 180°) rotated when displayed.
            image.Mutate(x => x.AutoOrient());

            // Strip all embedded metadata (privacy: removes GPS, camera info, author data, IPTC copyright fields; also reduces file size)
            image.Metadata.ExifProfile = null;
            image.Metadata.XmpProfile = null;
            image.Metadata.IccProfile = null;
            image.Metadata.IptcProfile = null;

            // 5. Generate S3 key prefix
            var keyPrefix = $"{awsOptions.S3.ImageKeyPrefix}/{tenantId}/{productId}/{imageId}";

            // 6. Encode variants one by one so we don't keep multiple full-size clones alive at once.
            // Upload still happens in parallel after encoding finishes.
            using var smallStream = await EncodeVariantAsync(image, SmallSize);
            using var mediumStream = await EncodeVariantAsync(image, MediumSize);
            using var largeStream = await EncodeVariantAsync(image, LargeSize);
            using var sourceStream = await EncodeSourceAsync(image);

            Task<Result>[] uploadTasks =
            [
                UploadToS3Async($"{keyPrefix}_small.webp", smallStream),
                UploadToS3Async($"{keyPrefix}_medium.webp", mediumStream),
                UploadToS3Async($"{keyPrefix}_large.webp", largeStream),
                UploadToS3Async($"{keyPrefix}_source.webp", sourceStream),
            ];

            Result[] results = await Task.WhenAll(uploadTasks);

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
                LogS3UploadFailed(LogCodes.S3UploadFail, keyPrefix, firstError.DeveloperMessage);
                return Result.Failure<string>(firstError);
            }

            LogS3UploadSucceeded(LogCodes.S3UploadOk, productId, keyPrefix);
            KuyumSmartTelemetry.Metrics.ImagesUploaded.Add(
                1,
                new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, tenantId)
            );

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
            // Each image key expands to 4 S3 objects (small, medium, large, source),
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
        // Generate S3 keys for all 4 variants (small, medium, large WebP thumbnails + lossless WebP source)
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

        var response = await s3Client.DeleteObjectsAsync(deleteRequest);

        // Track successful deletions
        var successfulS3Keys = response.DeletedObjects.Select(d => d.Key).ToHashSet();

        // Check each image: all 4 sizes must be deleted successfully
        var successfulKeys = imageKeys
            .Where(imageKey =>
                successfulS3Keys.Contains($"{imageKey}_small.webp")
                && successfulS3Keys.Contains($"{imageKey}_medium.webp")
                && successfulS3Keys.Contains($"{imageKey}_large.webp")
                && successfulS3Keys.Contains($"{imageKey}_source.webp")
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
    /// Example: "product-images/5/123/abc_small.webp" → "product-images/5/123/abc"
    /// (works for any configured key prefix)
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
            Small = $"{baseUrl}_small.webp",
            Medium = $"{baseUrl}_medium.webp",
            Large = $"{baseUrl}_large.webp",
            Source = $"{baseUrl}_source.webp",
        };
    }

    /// <summary>
    /// Clones <paramref name="source"/>, resizes the clone to fit within <paramref name="targetSize"/>px,
    /// encodes it as WebP, and returns a stream positioned at 0. Caller disposes the returned stream.
    /// </summary>
    private async Task<MemoryStream> EncodeVariantAsync(Image source, int targetSize)
    {
        using var clone = source.Clone(_ => { });
        // Resize so the longest side fits within targetSize px.
        // ResizeMode.Max preserves the original aspect ratio — no cropping, no padding.
        // e.g. a 1000×600 image resized to max 100 → output is 100×60, not 100×100.
        clone.Mutate(x => x.Resize(new ResizeOptions { Size = new(targetSize, targetSize), Mode = ResizeMode.Max }));
        // Encode to WebP lossy Q80 — 25-35% smaller than JPEG at equivalent visual quality.
        var ms = new MemoryStream();
        await clone.SaveAsWebpAsync(ms, new WebpEncoder { Quality = 80, FileFormat = WebpFileFormatType.Lossy });
        ms.Position = 0;
        return ms;
    } // clone disposed here; ms is returned to caller

    /// <summary>
    /// Clones <paramref name="image"/>, caps it at 2000px on the longest side (ResizeMode.Max),
    /// encodes as WebP lossy Q90, and returns a stream positioned at 0. Caller disposes the returned stream.
    /// Q90 matches frontend pre-processing quality — minimal generation loss when re-encoding
    /// browser-compressed WebP (Q90 → Q90). Direct API uploads (JPEG/PNG, no frontend) are also
    /// capped here, giving identical behaviour for all input sources with no conditional logic.
    /// 2000px is sufficient for AI APIs (GPT-4o / Claude Vision high-detail ≤ 2048px) and 2× upscaling.
    /// </summary>
    private async Task<MemoryStream> EncodeSourceAsync(Image image)
    {
        using var clone = image.Clone(_ => { });
        if (Math.Max(clone.Width, clone.Height) > 2000)
        {
            clone.Mutate(x => x.Resize(new ResizeOptions { Size = new(2000, 2000), Mode = ResizeMode.Max }));
        }
        var ms = new MemoryStream();
        await clone.SaveAsWebpAsync(ms, new WebpEncoder { Quality = 90, FileFormat = WebpFileFormatType.Lossy });
        ms.Position = 0;
        return ms;
    }

    /// <summary>PutObject to S3 for <paramref name="key"/>; all generated variants are stored as WebP.</summary>
    private async Task<Result> UploadToS3Async(string key, Stream stream)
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
