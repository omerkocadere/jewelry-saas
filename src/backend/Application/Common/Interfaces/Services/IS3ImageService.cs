namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Manages product images in Amazon S3 with multi-size thumbnail generation.
/// </summary>
/// <remarks>
/// <b>Image Sizes (4 variants, longest-side resize, aspect ratio preserved):</b>
/// Small (100px) — list thumbnails | Medium (400px) — product cards | Large (800px) — detail view | Original — full quality
///
/// <b>S3 Key Structure:</b> <c>product-images/{tenantId}/{productId}/{imageId}_{size}.jpg</c>
/// e.g. <c>product-images/5/123/abc-def-ghi_medium.jpg</c>
///
/// <b>URL Format (direct S3, virtual-hosted-style):</b>
/// <c>https://kuyumsmart.s3.{region}.amazonaws.com/product-images/{tenantId}/{productId}/{imageId}_{size}.jpg</c>
///
/// <b>Upload Pipeline:</b> validate magic bytes → strip EXIF → convert to JPEG 92% → resize 4 variants → parallel S3 upload
///
/// <b>Validation:</b> max 5MB, JPEG/PNG/WebP only, min 200px, max 8000px.
/// On S3 failure, successfully uploaded sizes are rolled back.
///
/// <b>Security:</b> tenant isolation via key prefix, bucket write restricted to backend only.
/// </remarks>
public interface IS3ImageService
{
    /// <summary>
    /// Uploads a product image to S3 and generates 4 thumbnail sizes (small, medium, large, original).
    /// </summary>
    /// <param name="tenantId">Tenant identifier for S3 folder isolation.</param>
    /// <param name="productId">Product identifier.</param>
    /// <param name="imageStream">Image stream (JPEG, PNG, or WebP; max 5MB; min 200px resolution).</param>
    /// <param name="fileName">Original filename (for format detection).</param>
    /// <returns>
    /// <see cref="Result{T}"/> with S3 key prefix on success (e.g., <c>product-images/5/123/abc-def-ghi</c>).
    /// Fails for invalid format, oversized file, or S3 upload error.
    /// </returns>
    Task<Result<string>> UploadProductImageAsync(int tenantId, int productId, Stream imageStream, string fileName);

    /// <summary>
    /// Deletes all 4 size variants of a product image from S3. Idempotent — succeeds if objects don't exist.
    /// </summary>
    /// <param name="imageKey">S3 key prefix without size suffix (e.g., <c>product-images/5/123/abc-def-ghi</c>).</param>
    Task<Result> DeleteProductImageAsync(string imageKey);

    /// <summary>
    /// Batch-deletes multiple product images using S3 DeleteObjects API. Returns partial success/failure per image key.
    /// </summary>
    /// <param name="imageKeys">S3 key prefixes without size suffix.</param>
    Task<Result<S3BatchDeleteResult>> DeleteProductImagesAsync(List<string> imageKeys);

    /// <summary>
    /// Generates direct S3 URLs for all 4 size variants of a product image. No network calls.
    /// </summary>
    /// <param name="imageKey">S3 key prefix without size suffix.</param>
    ProductImageUrls GetImageUrls(string imageKey);
}

/// <summary>Public URLs for all 4 size variants of a product image.</summary>
public record ProductImageUrls
{
    /// <summary>Max 100px longest-side. For list view thumbnails.</summary>
    public required string Small { get; init; }

    /// <summary>Max 400px longest-side. For product cards and gallery thumbnails.</summary>
    public required string Medium { get; init; }

    /// <summary>Max 800px longest-side. For detail pages.</summary>
    public required string Large { get; init; }

    /// <summary>Full quality original. For zoom/download.</summary>
    public required string Original { get; init; }
}

/// <summary>Result of a batch S3 image deletion.</summary>
public record S3BatchDeleteResult
{
    public required List<string> SuccessfulKeys { get; init; }
    public required List<S3DeleteError> FailedKeys { get; init; }
}

/// <summary>Details of a failed S3 deletion.</summary>
public record S3DeleteError
{
    public required string ImageKey { get; init; }

    /// <summary>AWS S3 error code (e.g., "AccessDenied", "InternalError").</summary>
    public required string ErrorCode { get; init; }

    public required string ErrorMessage { get; init; }
}
