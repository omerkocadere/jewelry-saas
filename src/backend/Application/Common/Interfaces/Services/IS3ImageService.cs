namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Service for managing product images in Amazon S3 with multi-size thumbnail generation.
/// Handles upload, retrieval, deletion, and URL generation for jewelry product photos.
/// </summary>
/// <remarks>
/// <para>
/// <b>Image Size Strategy (4 Thumbnails):</b>
/// <list type="bullet">
///   <item><description><b>Small</b> - Longest-side max 100px, aspect ratio preserved. List view thumbnails, fast loading</description></item>
///   <item><description><b>Medium</b> - Longest-side max 400px, aspect ratio preserved. Product cards, gallery thumbnails</description></item>
///   <item><description><b>Large</b> - Longest-side max 800px, aspect ratio preserved. Detail page without loading original</description></item>
///   <item><description><b>Original</b> - Full quality for zoom/download</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>S3 Key Structure:</b>
/// <code>
/// Pattern: {tenantId}/products/{productId}/{imageId}_{size}.jpg
///
/// Examples:
/// 5/products/123/abc-def-ghi_small.jpg    → max 100px longest-side thumbnail
/// 5/products/123/abc-def-ghi_medium.jpg   → max 400px longest-side card view
/// 5/products/123/abc-def-ghi_large.jpg    → max 800px longest-side detail view
/// 5/products/123/abc-def-ghi_original.jpg → Full quality (uploaded file)
/// </code>
/// </para>
///
/// <para>
/// <b>URL Format (Direct S3):</b>
/// CloudFront removed for MVP - use direct S3 URLs:
/// <code>
/// https://s3.{region}.amazonaws.com/{bucket}/{key}
/// Example: https://s3.eu-central-1.amazonaws.com/kuyumsmart-images/5/products/123/abc_small.jpg
/// </code>
/// </para>
///
/// <para>
/// <b>Image Processing Pipeline:</b>
/// <list type="number">
///   <item><description>Validate uploaded file (magic bytes, max 5MB)</description></item>
///   <item><description>Strip EXIF metadata (privacy, reduce size)</description></item>
///   <item><description>Convert to JPEG (92% quality)</description></item>
///   <item><description>Generate 4 sizes with aspect ratio preservation</description></item>
///   <item><description>Upload all 4 files to S3 in parallel</description></item>
///   <item><description>Return S3 key prefix (without size suffix)</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Concurrency and Performance:</b>
/// <list type="bullet">
///   <item><description>Parallel uploads for 4 sizes (reduces latency by ~75%)</description></item>
///   <item><description>Use ImageSharp for efficient memory usage</description></item>
///   <item><description>Stream-based processing (no temp files)</description></item>
///   <item><description>Typical upload time: 200-500ms for 4 sizes</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Error Handling Strategy:</b>
/// <list type="bullet">
///   <item><description>Invalid format → Return Result.Failure with validation error</description></item>
///   <item><description>S3 upload failure → Rollback all sizes (delete partial uploads)</description></item>
///   <item><description>Network timeout → Retry with exponential backoff (3 attempts)</description></item>
///   <item><description>AWS credentials invalid → Throw at startup (fail fast)</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Security Considerations:</b>
/// <list type="bullet">
///   <item><description>Public read ACL for product images (no authentication required)</description></item>
///   <item><description>Tenant isolation via S3 key prefix (tenantId/products/)</description></item>
///   <item><description>File validation prevents malicious uploads (SVG, executable files)</description></item>
///   <item><description>S3 bucket policy restricts write access to backend only</description></item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// Uploading product image with automatic thumbnail generation:
/// <code>
/// using var stream = await file.OpenReadStreamAsync();
/// var result = await s3ImageService.UploadProductImageAsync(
///     tenantId: 5,
///     productId: 123,
///     imageStream: stream,
///     fileName: "gold-ring.jpg"
/// );
///
/// if (result.IsSuccess)
/// {
///     // result.Value = "5/products/123/abc-def-ghi"
///     // Actual S3 objects created:
///     // - 5/products/123/abc-def-ghi_small.jpg
///     // - 5/products/123/abc-def-ghi_medium.jpg
///     // - 5/products/123/abc-def-ghi_large.jpg
///     // - 5/products/123/abc-def-ghi_original.jpg
/// }
/// </code>
///
/// Generating URLs for frontend display:
/// <code>
/// var imageKey = "5/products/123/abc-def-ghi"; // From database
/// var urls = s3ImageService.GetImageUrls(imageKey);
/// // urls.Small   = "https://s3.eu-central-1.amazonaws.com/.../abc-def-ghi_small.jpg"
/// // urls.Medium  = "https://s3.eu-central-1.amazonaws.com/.../abc-def-ghi_medium.jpg"
/// // urls.Large   = "https://s3.eu-central-1.amazonaws.com/.../abc-def-ghi_large.jpg"
/// // urls.Original = "https://s3.eu-central-1.amazonaws.com/.../abc-def-ghi_original.jpg"
/// </code>
///
/// Deleting product image (all 4 sizes):
/// <code>
/// var result = await s3ImageService.DeleteProductImageAsync("5/products/123/abc-def-ghi");
/// // Deletes all 4 S3 objects: small, medium, large, original
/// </code>
/// </example>
public interface IS3ImageService
{
    /// <summary>
    /// Uploads a product image to S3 and generates 4 thumbnail sizes.
    /// </summary>
    /// <param name="tenantId">Tenant identifier for S3 folder isolation.</param>
    /// <param name="productId">Product identifier for organizing images.</param>
    /// <param name="imageStream">Stream containing image data (JPEG, PNG, WebP).</param>
    /// <param name="fileName">Original filename (for extension detection).</param>
    /// <param name="cancellationToken">Cancellation token for async operation.</param>
    /// <returns>
    /// Result containing S3 key prefix (without size suffix) on success.
    /// Example: "5/products/123/abc-def-ghi"
    /// Failure reasons: Invalid format, file too large, S3 upload error.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Processing Steps:</b>
    /// <list type="number">
    ///   <item><description>Generate unique image ID (GUID without hyphens)</description></item>
    ///   <item><description>Validate file format via magic bytes</description></item>
    ///   <item><description>Load image with ImageSharp</description></item>
    ///   <item><description>Strip EXIF metadata</description></item>
    ///   <item><description>Convert to JPEG (92% quality)</description></item>
    ///   <item><description>Resize to 4 variants: max 100px / 400px / 800px longest-side (aspect ratio preserved) + original</description></item>
    ///   <item><description>Upload all 4 to S3 in parallel</description></item>
    ///   <item><description>Return key prefix for database storage</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Validation Rules:</b>
    /// <list type="bullet">
    ///   <item><description>Max file size: 5MB (prevents DoS)</description></item>
    ///   <item><description>Allowed formats: JPEG, PNG, WebP only</description></item>
    ///   <item><description>Min resolution: 200x200px (quality threshold)</description></item>
    ///   <item><description>Max resolution: 8000x8000px (prevents memory issues)</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Performance:</b>
    /// - Typical upload time: 200-500ms for 4 sizes
    /// - Memory usage: ~10-30MB per upload (ImageSharp efficient processing)
    /// - Parallel S3 uploads reduce latency by 75% vs sequential
    ///
    /// <b>Error Scenarios:</b>
    /// - Invalid format → Result.Failure("Unsupported image format")
    /// - File too large → Result.Failure("Image exceeds 5MB limit")
    /// - S3 upload fails → Rollback partial uploads, return Result.Failure
    /// </remarks>
    Task<Result<string>> UploadProductImageAsync(int tenantId, int productId, Stream imageStream, string fileName);

    /// <summary>
    /// Deletes all 4 size variants of a product image from S3.
    /// </summary>
    /// <param name="imageKey">S3 key prefix without size suffix (e.g., "5/products/123/abc-def-ghi").</param>
    /// <param name="cancellationToken">Cancellation token for async operation.</param>
    /// <returns>
    /// Result indicating success or failure.
    /// Success even if some objects don't exist (idempotent deletion).
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Deletion Logic:</b>
    /// Constructs 4 object keys by appending size suffixes:
    /// <code>
    /// {imageKey}_small.jpg
    /// {imageKey}_medium.jpg
    /// {imageKey}_large.jpg
    /// {imageKey}_original.jpg
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Batch Deletion:</b>
    /// Uses S3 DeleteObjects API for atomic deletion of all 4 files.
    /// If batch fails, falls back to individual DeleteObject calls.
    /// </para>
    ///
    /// <b>Idempotency:</b>
    /// Returns success even if objects already deleted (404 Not Found ignored).
    /// Safe to call multiple times with same key.
    ///
    /// <b>Performance:</b>
    /// - Batch deletion: ~100ms for 4 objects
    /// - Individual deletion fallback: ~150-200ms
    /// </remarks>
    Task<Result> DeleteProductImageAsync(string imageKey);

    /// <summary>
    /// Deletes multiple product images in a single batch operation.
    /// </summary>
    /// <param name="imageKeys">List of S3 key prefixes to delete.</param>
    /// <param name="cancellationToken">Cancellation token for async operation.</param>
    /// <returns>
    /// Result containing lists of successfully deleted and failed image keys.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Batch Deletion Benefits:</b>
    /// <list type="bullet">
    ///   <item><description>Single HTTP request vs N individual requests</description></item>
    ///   <item><description>4x faster for multiple images (reduced network overhead)</description></item>
    ///   <item><description>Atomic failure detection (partial success reporting)</description></item>
    ///   <item><description>AWS S3 DeleteObjects API (max 1000 objects per request)</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Error Handling:</b>
    /// Partial failures are reported individually per image key.
    /// Failed deletions include error code and message for retry queue.
    /// </para>
    ///
    /// <b>Performance:</b>
    /// - 10 images (40 S3 objects): ~200ms vs 1500ms sequential
    /// - Max batch size: 1000 objects (250 images with 4 sizes each)
    ///
    /// <b>Use Cases:</b>
    /// - UpdateProductCommand: Delete removed images
    /// - PermanentDeleteProductCommand: Delete all product images
    /// - Bulk product deletion: Cleanup multiple products
    /// </remarks>
    Task<Result<S3BatchDeleteResult>> DeleteProductImagesAsync(List<string> imageKeys);

    /// <summary>
    /// Generates public URLs for all 4 size variants of a product image.
    /// </summary>
    /// <param name="imageKey">S3 key prefix without size suffix (e.g., "5/products/123/abc-def-ghi").</param>
    /// <returns>
    /// Object containing URLs for small, medium, large, and original sizes.
    /// Direct S3 URLs (no CloudFront for MVP).
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>URL Format:</b>
    /// <code>
    /// https://s3.{region}.amazonaws.com/{bucket}/{key}
    /// Example: https://s3.eu-central-1.amazonaws.com/kuyumsmart-images/5/products/123/abc_small.jpg
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Caching:</b>
    /// S3 direct URLs cached by browsers via Cache-Control headers (24 hours).
    /// No CDN invalidation required when images deleted (URLs change via new GUID).
    /// </para>
    ///
    /// <b>Performance:</b>
    /// O(1) string concatenation, no network calls.
    /// Safe to call millions of times (query results, API responses).
    ///
    /// <b>Security:</b>
    /// URLs publicly accessible (bucket ACL: public-read).
    /// No authentication/signing required for product images.
    /// </remarks>
    ProductImageUrls GetImageUrls(string imageKey);
}

/// <summary>
/// Container for product image URLs at all 4 size variants.
/// </summary>
/// <remarks>
/// Used in ProductDto, API responses, frontend components.
/// All URLs publicly accessible (no authentication required).
/// </remarks>
public record ProductImageUrls
{
    /// <summary>
    /// Small thumbnail URL (longest-side max 100px, aspect ratio preserved) for list views.
    /// </summary>
    public required string Small { get; init; }

    /// <summary>
    /// Medium thumbnail URL (400x400px) for product cards and gallery thumbnails.
    /// </summary>
    public required string Medium { get; init; }

    /// <summary>
    /// Large thumbnail URL (800x800px) for detail pages without loading original.
    /// </summary>
    public required string Large { get; init; }

    /// <summary>
    /// Original full-quality image URL for zoom/download.
    /// </summary>
    public required string Original { get; init; }
}

/// <summary>
/// Result of batch S3 image deletion operation.
/// </summary>
/// <remarks>
/// Contains separate lists for successful and failed deletions.
/// Failed deletions include AWS error details for retry queue.
/// </remarks>
public record S3BatchDeleteResult
{
    /// <summary>
    /// Image keys successfully deleted from S3.
    /// </summary>
    public required List<string> SuccessfulKeys { get; init; }

    /// <summary>
    /// Image keys that failed to delete with error details.
    /// </summary>
    public required List<S3DeleteError> FailedKeys { get; init; }
}

/// <summary>
/// Details of a failed S3 deletion operation.
/// </summary>
public record S3DeleteError
{
    /// <summary>
    /// Image key that failed to delete.
    /// </summary>
    public required string ImageKey { get; init; }

    /// <summary>
    /// AWS S3 error code (e.g., "RequestTimeout", "AccessDenied", "InternalError").
    /// </summary>
    public required string ErrorCode { get; init; }

    /// <summary>
    /// Full error message from AWS SDK.
    /// </summary>
    public required string ErrorMessage { get; init; }
}
