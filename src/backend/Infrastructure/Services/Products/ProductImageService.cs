using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Domain.Products;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Images;
using SixLabors.ImageSharp;

namespace KuyumSmart.Infrastructure.Services.Products;

/// <summary>
/// Manages product images in object storage (S3 today, reached through <see cref="IObjectStorage"/> so the
/// provider can be swapped without touching this class): validates, encodes 2 WebP lossy Q80 tiles
/// (160 / 640px longest-side), 1 WebP lossy Q85 display image (max 1600px longest-side), and 1 WebP lossy
/// Q90 source (max 2048px longest-side) sequentially, strips EXIF, uploads all variants in parallel, and
/// returns the key prefix. Aspect ratio is always preserved — no cropping or padding. Display URLs are
/// produced separately by <see cref="ICloudFrontSigningService"/>; this service only writes and deletes.
/// Thumbnail pattern: <c>{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp</c>
/// Source pattern:    <c>{prefix}/{tenantId}/{productId}/{imageId}_source.webp</c>
/// The prefix is configurable via <c>AWS:S3:ImageKeyPrefix</c> (default: "product-images").
/// </summary>
public partial class ProductImageService(
    IObjectStorage storage,
    IOptions<AwsOptions> awsOptions,
    IOptions<ImageOptions> imageOptions,
    ILogger<ProductImageService> logger
) : IProductImageService
{
    private readonly IObjectStorage storage = storage;
    private readonly AwsOptions awsOptions = awsOptions.Value;
    private readonly ImageOptions imageOptions = imageOptions.Value;

    // ============================================================
    // Fields & constants
    // ============================================================

    // Display-variant longest-side targets (pixels), sized per frontend surface for the common device
    // (see docs/IMAGE-MANAGEMENT.md §8): Small = table/gallery thumbnails, Medium = grid cards + table
    // zoom-preview, Large = detail main image + RFID handheld (the biggest variant a client is shown, hence
    // WebpEncoding.DisplayQuality). The source cap is the shared WebpEncoding.SourceMaxDimension.
    //
    // Large is 1600, not 1280, because the RFID handheld now shows product photos full-screen on a
    // 1080-wide panel. The cap applies to the *longest* side, so a portrait 9:16 photo yields only
    // 720px of width at 1280 — a 1.5x upscale on that device. 1600 yields ~900px, near 1:1. It stops
    // short of 1920 (which would match exactly) so Large stays a distinct step below the 2048 source
    // rather than a near-duplicate of it, and because bytes grow 1.77x at 1920 against 1.30x at 1600.
    private const int SmallSize = 160;
    private const int MediumSize = 640;
    private const int LargeSize = 1600;

    private const string WebpContentType = "image/webp";

    /// <summary>
    /// Encoding settings per stored variant: longest-side cap and WebP quality. The variant set itself is
    /// <see cref="ProductImageVariant"/> — this table only says how each one is encoded, so the encode/upload,
    /// delete, and URL-resolution paths cannot drift apart. Adding a variant is one enum member plus one row
    /// here; the delete path picks it up automatically via <see cref="VariantKeys"/>. Order only sets the
    /// (deterministic) encode/upload sequence; it has no effect on correctness.
    /// </summary>
    private static readonly (ProductImageVariant Variant, int MaxSize, int Quality)[] Variants =
    [
        (ProductImageVariant.Small, SmallSize, WebpEncoding.TileQuality),
        (ProductImageVariant.Medium, MediumSize, WebpEncoding.TileQuality),
        (ProductImageVariant.Large, LargeSize, WebpEncoding.DisplayQuality),
        (ProductImageVariant.Source, WebpEncoding.SourceMaxDimension, WebpEncoding.SourceQuality),
    ];

    // ============================================================
    // Public API
    // ============================================================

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
            // 1. Shared ingest prelude (validate → full decode → EXIF-bake + metadata strip) — one sequence
            //    with the AI Studio ingestion path, so the two can never drift in what they accept.
            var load = await ImageDecoder.LoadNormalizedAsync(imageStream, imageOptions, cancellationToken);
            if (load.IsFailure)
                return Result.Failure<string>(load.Error);
            using var image = load.Value;

            // 2. Build the object-storage key prefix around a fresh image ID. productId is kept in the path so
            //    the bucket can be browsed per product; each variant's full key is this prefix + its
            //    ProductImageVariant suffix.
            var imageId = Guid.NewGuid().ToString("N");
            var keyPrefix = $"{awsOptions.S3.ImageKeyPrefix}/{tenantId}/{productId}/{imageId}";

            // 3. Encode every variant up front, one at a time. EncodeResizedAsync clones the source per call, so
            //    encoding sequentially keeps at most one extra full-size clone alive (vs. up to N if run in
            //    parallel) — a deliberate memory-over-latency trade. The source matches the frontend Q90
            //    pre-compression, so re-encoding a browser-compressed WebP is near-lossless.
            var variantStreams = new List<MemoryStream>(Variants.Length);
            try
            {
                foreach (var (_, maxSize, quality) in Variants)
                    variantStreams.Add(
                        await WebpEncoding.EncodeResizedAsync(image, maxSize, quality, cancellationToken)
                    );

                // 4. Upload every encoded variant in parallel once all encoding has finished.
                var uploadTasks = new Task<Result>[Variants.Length];
                for (var i = 0; i < Variants.Length; i++)
                    uploadTasks[i] = PutVariantAsync(
                        keyPrefix + Variants[i].Variant.Suffix(),
                        variantStreams[i],
                        cancellationToken
                    );

                var results = await Task.WhenAll(uploadTasks);

                // 5. On any upload failure, roll back the whole image.
                var failures = results.Where(r => r.IsFailure).ToList();
                if (failures.Count != 0)
                {
                    // Best-effort rollback of the variants that did upload (awaited, but never throws). Asking to
                    // delete the variants that never uploaded is harmless — object-storage delete treats a missing
                    // key as a no-op; any genuinely orphaned object is surfaced via the StorageDeletionsFailed metric.
                    await DeleteProductImagesAsync([keyPrefix], cancellationToken);

                    var firstError = failures[0].Error;
                    LogUploadFailed(LogCodes.S3UploadFail, keyPrefix, firstError.DeveloperMessage);
                    return Result.Failure<string>(firstError);
                }
            }
            finally
            {
                // Free the encoded buffers as soon as the uploads settle — whether they succeeded, failed, or an
                // encode threw mid-way (only the streams produced so far are in the list, so this never NREs).
                foreach (var stream in variantStreams)
                    await stream.DisposeAsync();
            }

            LogUploadSucceeded(LogCodes.S3UploadOk, Variants.Length, productId, keyPrefix);
            KuyumSmartTelemetry.Metrics.ImagesUploaded.Add(
                1,
                new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, tenantId)
            );

            // 6. Return key prefix (without size suffix).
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

    /// <inheritdoc />
    public async Task DeleteProductImagesAsync(List<string> imageKeys, CancellationToken cancellationToken = default)
    {
        if (imageKeys.Count == 0)
            return;

        try
        {
            // Expand each image key into its stored variant objects and delete them in one batch — the storage
            // port transparently chunks to the 1000-object per-request limit and counts any failed deletes
            // (cost-only orphans) via the StorageDeletionsFailed metric.
            var variantKeys = imageKeys.SelectMany(VariantKeys).ToList();
            var result = await storage.DeleteManyAsync(variantKeys, cancellationToken);

            // Log the exact keys that failed (each embeds tenant/product/imageId in its path), so an orphan can
            // be traced straight back to its product instead of correlating an opaque count against timestamps.
            if (result.Failed.Count != 0)
                LogDeletePartiallyFailed(
                    result.Failed.Count,
                    variantKeys.Count,
                    string.Join(", ", result.Failed.Select(f => f.Key))
                );
        }
        catch (Exception ex)
        {
            // Best-effort cleanup: never throw. A failed delete only leaves cost-only orphaned objects (no
            // data-integrity risk), surfaced via the StorageDeletionsFailed metric (emitted in S3ObjectStorage).
            // The image keys are logged so the orphaned objects can still be reclaimed manually if ever needed.
            LogBatchDeleteException(ex, imageKeys.Count, string.Join(", ", imageKeys));
        }
    }

    /// <inheritdoc />
    public string SourceObjectKey(string imageKey) => imageKey + ProductImageVariant.Source.Suffix();

    // ============================================================
    // Helpers
    // ============================================================

    /// <summary>Expands an image key prefix into the exact object keys of its stored variants.</summary>
    private static IEnumerable<string> VariantKeys(string imageKey) =>
        Enum.GetValues<ProductImageVariant>().Select(variant => imageKey + variant.Suffix());

    /// <summary>Stores a single variant under <paramref name="key"/> via the storage port; all variants are WebP.</summary>
    private async Task<Result> PutVariantAsync(string key, Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            await storage.PutAsync(key, stream, WebpContentType, cancellationToken);
            return Result.Success();
        }
        catch (Exception ex)
        {
            LogVariantPutFailed(ex, key);
            return Result.Failure(ImageErrors.UploadFailed);
        }
    }

    // ============================================================
    // Logging
    // ============================================================

    [LoggerMessage(
        LogLevel.Warning,
        "Object storage batch delete: {FailedCount}/{TotalCount} objects failed (orphaned, cost-only; see "
            + "StorageDeletionsFailed metric). Failed keys: {FailedKeys}"
    )]
    private partial void LogDeletePartiallyFailed(int failedCount, int totalCount, string failedKeys);

    [LoggerMessage(LogLevel.Error, "Object storage upload failed [{LogCode}] for {KeyPrefix}: {Error}")]
    private partial void LogUploadFailed(string logCode, string keyPrefix, string error);

    [LoggerMessage(
        LogLevel.Information,
        "Object storage upload succeeded [{LogCode}]: {VariantCount} image variants for product {ProductId}, key: {KeyPrefix}"
    )]
    private partial void LogUploadSucceeded(string logCode, int variantCount, int productId, string keyPrefix);

    [LoggerMessage(LogLevel.Error, "Image processing failed for product {ProductId}")]
    private partial void LogImageProcessingFailed(Exception exception, int productId);

    [LoggerMessage(LogLevel.Error, "Object storage batch delete failed for {Count} image(s): {ImageKeys}")]
    private partial void LogBatchDeleteException(Exception exception, int count, string imageKeys);

    [LoggerMessage(LogLevel.Error, "Failed to upload {Key} to object storage")]
    private partial void LogVariantPutFailed(Exception exception, string key);
}
