namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Generates CloudFront signed URLs for product images, enabling private content delivery.
/// </summary>
/// <remarks>
/// When CloudFront is configured, all URLs are signed with a daily-snap expiry
/// (midnight UTC of the next day). This makes the signature deterministic for the entire day,
/// allowing browsers to cache the signed URL for up to 24 hours.
///
/// When CloudFront is not configured (e.g., local development), direct S3 URLs are returned as fallback.
/// </remarks>
public interface ICloudFrontSigningService
{
    /// <summary>
    /// Generates signed CloudFront URLs for all 4 size variants of a product image.
    /// </summary>
    /// <param name="imageKey">
    /// S3 key prefix without size suffix (e.g., <c>product-images/5/123/abc-def-ghi</c>).
    /// </param>
    /// <returns>
    /// <see cref="ProductImageUrls"/> with CloudFront signed URLs valid until midnight UTC of the next day.
    /// Returns direct S3 URLs when CloudFront is not configured.
    /// </returns>
    ProductImageUrls GetSignedImageUrls(string imageKey);
}
