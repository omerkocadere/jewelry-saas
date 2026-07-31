namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Manages product images in Amazon S3 with multi-size variant generation.
/// </summary>
/// <remarks>
/// <b>Image Sizes (4 variants, longest-side resize, aspect ratio preserved):</b> the set is
/// <see cref="KuyumSmart.Domain.Products.ProductImageVariant"/> — Small (160px) list thumbnails |
/// Medium (640px) product cards | Large (1600px) detail view + RFID handheld | Source (max 2048px) archival master.
/// Pixel caps live in <c>ProductImageService</c>; do not restate them elsewhere.
///
/// <b>S3 Key Structure:</b> the stored key is a prefix; each variant's object key is that prefix plus
/// <c>ProductImageVariant.Suffix()</c>, e.g. <c>{prefix}/5/123/abc-def-ghi_medium.webp</c> where prefix
/// is <c>AWS:S3:ImageKeyPrefix</c>.
///
/// <b>Upload Pipeline:</b> validate magic bytes → strip EXIF → encode 2 WebP tiles (Q80: Small, Medium)
/// + Large and Source (Q90) → parallel S3 upload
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
    /// Uploads a product image to S3, generating every <see cref="KuyumSmart.Domain.Products.ProductImageVariant"/>.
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
    /// Best-effort batch delete of product images (each key expands to its stored size variants). Fire-and-forget:
    /// never throws and returns no result — a failed delete only leaves cost-only orphaned objects, surfaced via the
    /// <c>StorageDeletionsFailed</c> metric. Use for post-commit / compensation cleanup, not user-facing deletes.
    /// </summary>
    /// <param name="imageKeys">S3 key prefixes without size suffix.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task DeleteProductImagesAsync(List<string> imageKeys, CancellationToken cancellationToken = default);

    /// <summary>
    /// The exact object key of a product image's stored full-quality source variant — the suffix scheme
    /// stays this service's knowledge. Used by flows that reuse an existing product photo server-side (e.g.
    /// an AI Studio render started from the product gallery copies this object storage-side instead of the
    /// client re-uploading bytes the platform already holds).
    /// </summary>
    /// <param name="imageKey">S3 key prefix without size suffix (as stored on <c>ProductImage.ImageKey</c>).</param>
    string SourceObjectKey(string imageKey);
}
