namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Manages product images in Amazon S3 with multi-size variant generation.
/// </summary>
/// <remarks>
/// <b>Image Sizes (4 variants, longest-side resize, aspect ratio preserved):</b>
/// Small (100px) — list thumbnails | Medium (400px) — product cards | Large (800px) — detail view | Source (max 2048px) — full quality
///
/// <b>S3 Key Structure:</b> thumbnails <c>..._small|medium|large.webp</c> + source <c>..._source.webp</c>
/// e.g. <c>{prefix}/5/123/abc-def-ghi_medium.webp</c> where prefix is <c>AWS:S3:ImageKeyPrefix</c>
///
/// <b>Upload Pipeline:</b> validate magic bytes → strip EXIF → encode 3 WebP lossy thumbnails (Q80) + 1 WebP lossy source (Q90) → parallel S3 upload
///
/// <b>Validation:</b> max 5MB, JPEG/PNG/WebP only, min 200px, max 8000px. On S3 failure, uploaded variants are rolled back.
///
/// <b>URLs:</b> generated separately by <see cref="ICloudFrontSigningService"/> (signed CloudFront URLs in production, direct S3 in dev).
/// This service only writes and deletes; it never builds display URLs.
///
/// <b>Security:</b> tenant isolation via key prefix, bucket write restricted to backend only.
/// </remarks>
public interface IProductImageService
{
    /// <summary>
    /// Uploads a product image to S3 and generates 3 WebP thumbnails (small, medium, large) plus a WebP source.
    /// </summary>
    /// <remarks>
    /// The S3 upload is a non-transactional side effect, so callers should run it OUTSIDE their retriable DB
    /// transaction (connection-resiliency retries can replay a transactional delegate, and a replay must never
    /// re-run the upload). Persist the returned key on a <c>ProductImage</c> row in a short DB write; if that
    /// write fails, the caller is responsible for deleting the uploaded key via
    /// <see cref="DeleteProductImagesAsync"/> (compensation) — there is no bucket-scanning orphan reconciliation.
    /// </remarks>
    /// <param name="tenantId">Tenant identifier for S3 folder isolation.</param>
    /// <param name="productId">Owning product ID — kept in the key path for per-product bucket browsing.</param>
    /// <param name="imageStream">Image stream (JPEG, PNG, or WebP; max 5MB; min 200px resolution).</param>
    /// <param name="fileName">Original filename (for format detection).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// <see cref="Result{T}"/> with S3 key prefix on success (e.g., <c>{prefix}/5/123/abc-def-ghi</c> where prefix is <c>AWS:S3:ImageKeyPrefix</c>).
    /// Fails for invalid format, oversized file, or S3 upload error.
    /// </returns>
    Task<Result<string>> UploadProductImageAsync(
        int tenantId,
        int productId,
        Stream imageStream,
        string fileName,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Batch-deletes multiple product images using S3 DeleteObjects API. Returns partial success/failure per image key.
    /// </summary>
    /// <param name="imageKeys">S3 key prefixes without size suffix.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<ImageBatchDeleteResult>> DeleteProductImagesAsync(
        List<string> imageKeys,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// Outcome of a batch product-image deletion, reported at <b>image</b> granularity (one entry per image key,
/// not per stored variant). An image counts as deleted only when all of its size variants were removed.
/// This is the provider-agnostic image-layer view; the underlying object-level outcome is
/// <see cref="ObjectBatchDeleteResult"/>.
/// </summary>
public record ImageBatchDeleteResult
{
    /// <summary>Image key prefixes whose every variant was deleted.</summary>
    public required List<string> SuccessfulKeys { get; init; }

    public required List<ImageDeleteError> FailedKeys { get; init; }
}

/// <summary>Details of a failed product-image deletion (image granularity).</summary>
public record ImageDeleteError
{
    /// <summary>Image key prefix (without size-variant suffix) that failed to delete.</summary>
    public required string ImageKey { get; init; }

    /// <summary>Provider error code propagated from the storage port (e.g., "AccessDenied", "InternalError").</summary>
    public required string ErrorCode { get; init; }

    public required string ErrorMessage { get; init; }
}
