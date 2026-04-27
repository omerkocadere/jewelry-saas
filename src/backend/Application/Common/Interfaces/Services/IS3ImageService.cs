namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Manages product images in Amazon S3 with multi-size thumbnail generation.
/// </summary>
/// <remarks>
/// <b>Image Sizes (4 variants, longest-side resize, aspect ratio preserved):</b>
/// Small (100px) — list thumbnails | Medium (400px) — product cards | Large (800px) — detail view | Source — full quality
///
/// <b>S3 Key Structure:</b> thumbnails <c>..._small|medium|large.webp</c> + source <c>..._source.webp</c> (lossless)
/// e.g. <c>{prefix}/5/123/abc-def-ghi_medium.webp</c> / <c>{prefix}/5/123/abc-def-ghi_source.webp</c> where prefix is <c>AWS:S3:ImageKeyPrefix</c>
///
/// <b>URL Format (direct S3, virtual-hosted-style):</b>
/// Thumbnails: <c>https://kuyumsmart.s3.{region}.amazonaws.com/{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp</c>
/// Source:     <c>https://kuyumsmart.s3.{region}.amazonaws.com/{prefix}/{tenantId}/{productId}/{imageId}_source.webp</c>
///
/// <b>Upload Pipeline:</b> validate magic bytes → strip EXIF → resize 3 WebP lossy variants (Q80) + save lossless WebP source → parallel S3 upload
///
/// <b>Validation:</b> max 5MB, JPEG/PNG/WebP only, min 200px, max 8000px.
/// On S3 failure, successfully uploaded sizes are rolled back.
///
/// <b>Security:</b> tenant isolation via key prefix, bucket write restricted to backend only.
/// </remarks>
public interface IS3ImageService
{
    /// <summary>
    /// Uploads a product image to S3 and generates 3 WebP thumbnails (small, medium, large) plus a lossless WebP source.
    /// </summary>
    /// <param name="tenantId">Tenant identifier for S3 folder isolation.</param>
    /// <param name="productId">Product identifier.</param>
    /// <param name="imageStream">Image stream (JPEG, PNG, or WebP; max 5MB; min 200px resolution).</param>
    /// <param name="fileName">Original filename (for format detection).</param>
    /// <returns>
    /// <see cref="Result{T}"/> with S3 key prefix on success (e.g., <c>{prefix}/5/123/abc-def-ghi</c> where prefix is <c>AWS:S3:ImageKeyPrefix</c>).
    /// Fails for invalid format, oversized file, or S3 upload error.
    /// </returns>
    Task<Result<string>> UploadProductImageAsync(int tenantId, int productId, Stream imageStream, string fileName);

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

    /// <summary>Lossless WebP source (EXIF stripped). For AI processing, data export, and downloads.</summary>
    public required string Source { get; init; }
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
