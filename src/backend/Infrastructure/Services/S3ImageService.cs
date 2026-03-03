using Amazon.S3;
using Amazon.S3.Model;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Manages product images in AWS S3: validates, resizes to 4 variants (max 100 / 400 / 800px longest-side + original),
/// strips EXIF, converts to JPEG, uploads in parallel, and returns the key prefix.
/// Aspect ratio is always preserved — no cropping or padding.
/// Key pattern: <c>{tenantId}/products/{productId}/{imageId}_{size}.jpg</c>
/// </summary>
public class S3ImageService(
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
            // 1. Validate file size
            if (imageStream.Length > imageOptions.MaxFileSizeBytes)
            {
                return Result.Failure<string>(ImageErrors.FileTooLarge(imageOptions.MaxFileSizeBytes / 1024 / 1024));
            }

            // 1a. Fast-fail format check via stream header signatures.
            // DetectFormatAsync reads only the first few bytes to identify the image format,
            // rejecting non-image files cheaply before the expensive full LoadAsync decoding.
            // Note: This does NOT protect against polyglot files with valid magic bytes.
            var format = await Image.DetectFormatAsync(imageStream);
            imageStream.Position = 0; // DetectFormatAsync advances the stream; reset for LoadAsync
            if (format is not (JpegFormat or PngFormat or WebpFormat))
                return Result.Failure<string>(ImageErrors.InvalidFormat);

            // 2. Generate unique image ID
            var imageId = Guid.NewGuid().ToString("N");

            // 3. Load and validate image
            using var image = await Image.LoadAsync(imageStream);

            if (image.Width < imageOptions.MinResolution || image.Height < imageOptions.MinResolution)
            {
                return Result.Failure<string>(ImageErrors.ResolutionTooLow(imageOptions.MinResolution));
            }

            if (image.Width > imageOptions.MaxResolution || image.Height > imageOptions.MaxResolution)
            {
                return Result.Failure<string>(ImageErrors.ResolutionTooHigh(imageOptions.MaxResolution));
            }

            // 4. Strip EXIF metadata (privacy, smaller file size)
            image.Metadata.ExifProfile = null;

            // 5. Generate S3 key prefix
            var keyPrefix = $"{tenantId}/products/{productId}/{imageId}";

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
                // Rollback: Delete successfully uploaded files
                await DeleteProductImageAsync(keyPrefix);

                var firstError = failures[0].Error;
                logger.LogError("S3 upload failed for {KeyPrefix}: {Error}", keyPrefix, firstError.DeveloperMessage);
                return Result.Failure<string>(firstError);
            }

            logger.LogInformation(
                "Successfully uploaded 4 image sizes for Product {ProductId}, Tenant {TenantId}, Key: {KeyPrefix}",
                productId,
                tenantId,
                keyPrefix
            );

            // 8. Return key prefix (without size suffix)
            return Result.Success(keyPrefix);
        }
        catch (UnknownImageFormatException)
        {
            return Result.Failure<string>(ImageErrors.InvalidFormat);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Image processing failed for tenant {TenantId}, product {ProductId}",
                tenantId,
                productId
            );
            return Result.Failure<string>(ImageErrors.ProcessingFailed(ex.Message));
        }
    }

    /// <inheritdoc />
    public async Task<Result> DeleteProductImageAsync(string imageKey)
    {
        try
        {
            // Generate keys for all 4 sizes
            string[] keys =
            [
                $"{imageKey}_small.jpg",
                $"{imageKey}_medium.jpg",
                $"{imageKey}_large.jpg",
                $"{imageKey}_original.jpg",
            ];

            // Delete all objects in parallel
            var deleteTasks = keys.Select(key =>
                s3Client.DeleteObjectAsync(new() { BucketName = awsOptions.S3.BucketName, Key = key })
            );

            await Task.WhenAll(deleteTasks);

            logger.LogInformation("Successfully deleted 4 image sizes for Key: {ImageKey}", imageKey);

            return Result.Success();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to delete images for {ImageKey}", imageKey);
            return Result.Failure(ImageErrors.DeletionFailed(ex.Message));
        }
    }

    /// <inheritdoc />
    public async Task<Result<S3BatchDeleteResult>> DeleteProductImagesAsync(List<string> imageKeys)
    {
        if (imageKeys.Count == 0)
        {
            return Result.Success(new S3BatchDeleteResult { SuccessfulKeys = [], FailedKeys = [] });
        }

        try
        {
            // Generate S3 keys for all 4 sizes (small, medium, large, original)
            var allS3Keys = imageKeys
                .SelectMany(key =>
                    new[] { $"{key}_small.jpg", $"{key}_medium.jpg", $"{key}_large.jpg", $"{key}_original.jpg" }
                )
                .ToList();

            var deleteRequest = new DeleteObjectsRequest
            {
                BucketName = awsOptions.S3.BucketName,
                Objects = [.. allS3Keys.Select(key => new KeyVersion { Key = key })], // KeyVersion lacks parameterless ctor; explicit type required
                Quiet = false, // Return both deleted and error objects
            };

            var response = await s3Client.DeleteObjectsAsync(deleteRequest);

            // Track successful deletions
            var successfulS3Keys = response.DeletedObjects.Select(d => d.Key).ToHashSet();

            // Check each image: all 4 sizes must be deleted successfully
            var successfulKeys = imageKeys
                .Where(imageKey =>
                    new[]
                    {
                        $"{imageKey}_small.jpg",
                        $"{imageKey}_medium.jpg",
                        $"{imageKey}_large.jpg",
                        $"{imageKey}_original.jpg",
                    }.All(successfulS3Keys.Contains)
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

            return Result.Success(new S3BatchDeleteResult { SuccessfulKeys = successfulKeys, FailedKeys = failedKeys });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "S3 batch delete failed for {Count} images", imageKeys.Count);
            return Result.Failure<S3BatchDeleteResult>(ImageErrors.DeletionFailed(ex.Message));
        }
    }

    /// <summary>
    /// Extracts image key prefix from S3 object key.
    /// Example: "5/products/123/abc_small.jpg" → "5/products/123/abc"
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

        // Generate direct S3 URLs (no CloudFront for MVP)
        var baseUrl = $"https://s3.{region}.amazonaws.com/{bucket}/{imageKey}";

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
            logger.LogError(ex, "Failed to upload {Key} to S3", key);
            return Result.Failure(ImageErrors.UploadFailed(key, ex.Message));
        }
    }
}

/// <summary>Domain errors for image operations. All errors are <c>static readonly</c> per project conventions.</summary>
public static class ImageErrors
{
    public static readonly Error InvalidFormat = Error.Validation(
        "Image.InvalidFormat",
        "Geçersiz görsel formatı. Sadece JPEG, PNG ve WebP desteklenir."
    );

    public static Error FileTooLarge(long maxSizeMB) =>
        Error.Validation("Image.FileTooLarge", $"Dosya boyutu {maxSizeMB}MB limitini aşıyor.");

    public static Error ResolutionTooLow(int minResolution) =>
        Error.Validation(
            "Image.ResolutionTooLow",
            $"Görsel çözünürlüğü çok düşük. Minimum {minResolution}x{minResolution}px gerekli."
        );

    public static Error ResolutionTooHigh(int maxResolution) =>
        Error.Validation(
            "Image.ResolutionTooHigh",
            $"Görsel çözünürlüğü çok yüksek. Maksimum {maxResolution}x{maxResolution}px."
        );

    public static Error ProcessingFailed(string details) =>
        Error.Problem("Image.ProcessingFailed", $"Görsel işleme başarısız: {details}");

    public static Error UploadFailed(string key, string details) =>
        Error.Problem("Image.UploadFailed", $"Görsel yükleme başarısız '{key}': {details}");

    public static Error DeletionFailed(string details) =>
        Error.Problem("Image.DeletionFailed", $"Görsel silme başarısız: {details}");
}
