using System.Text.Json.Serialization;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Data Transfer Object for ProductImage entity with S3 direct URLs.
/// Contains URLs for all image size variants (small, medium, large, original).
/// </summary>
/// <remarks>
/// <para>
/// <b>Image Sizes:</b>
/// <list type="table">
///   <item><term>Small</term><description>Longest-side max 100px (aspect ratio preserved) - Thumbnails, list views</description></item>
///   <item><term>Medium</term><description>Longest-side max 400px (aspect ratio preserved) - Product cards, detail views</description></item>
///   <item><term>Large</term><description>Longest-side max 800px (aspect ratio preserved) - Gallery popups, zoomed views</description></item>
///   <item><term>Original</term><description>Full resolution - Downloads, print labels</description></item>
/// </list>
/// </para>
/// </remarks>
public class ProductImageDto
{
    /// <summary>
    /// Database ID of the ProductImage entity.
    /// Used for: Image deletion, drag-drop reordering in edit mode.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// S3 key for the image (without size suffix or extension).
    /// Format: {tenantId}/products/{productId}/{imageId}
    /// Example: "123/products/456/abc123"
    /// Used for: Image deletion, main image setting, reordering.
    /// </summary>
    [JsonIgnore]
    public string ImageKey { get; set; } = string.Empty;

    public string OriginalFileName { get; set; } = string.Empty;

    /// <summary>
    /// Direct S3 URL for small image (longest-side max 100px, aspect ratio preserved).
    /// Used in: all thumbnails — product list table rows, detail gallery thumbnails, edit dialog grid.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SmallUrl { get; set; }

    /// <summary>
    /// Direct S3 URL for medium image (longest-side max 400px, aspect ratio preserved).
    /// Used in: product list grid-card view (via <see cref="ProductSummaryDto"/> only).
    /// Intentionally left null on detail/edit responses — those views use Small + Large.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MediumUrl { get; set; }

    /// <summary>
    /// Direct S3 URL for large image (longest-side max 800px, aspect ratio preserved).
    /// Used in: product detail main gallery image.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LargeUrl { get; set; }

    /// <summary>
    /// Direct S3 URL for original full-resolution image.
    /// Used in: AI processing, data exports, downloads, print labels.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceUrl { get; set; }

    /// <summary>
    /// Display order for gallery sequence (ascending).
    /// Lower values appear first. DisplayOrder = 1 is the main/primary image.
    /// </summary>
    public int DisplayOrder { get; set; }
}
