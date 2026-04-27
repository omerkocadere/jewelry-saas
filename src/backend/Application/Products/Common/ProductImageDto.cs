using System.Text.Json.Serialization;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Data Transfer Object for a product image with signed CloudFront URLs.</summary>
public class ProductImageDto
{
    /// <summary>Database ID of the ProductImage entity. Used for deletion and reordering.</summary>
    public int Id { get; set; }

    /// <summary>
    /// S3 key for the image (without size suffix or extension).
    /// Format: {AWS:S3:ImageKeyPrefix}/{tenantId}/{productId}/{imageId}
    /// Used for: deletion, main image setting, reordering.
    /// </summary>
    public string ImageKey { get; set; } = string.Empty;

    public string OriginalFileName { get; set; } = string.Empty;

    /// <summary>Signed URL for the small thumbnail (max 100px). Used in list rows, gallery thumbnails, edit grid.</summary>
    public string? SmallUrl { get; set; }

    /// <summary>
    /// Signed URL for the medium image (max 400px).
    /// Used in product list grid-card view only. Left null on detail/edit responses.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MediumUrl { get; set; }

    /// <summary>Signed URL for the large image (max 800px). Used in product detail gallery.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LargeUrl { get; set; }

    /// <summary>Display order for gallery sequence (ascending). DisplayOrder = 1 is the primary image.</summary>
    public int DisplayOrder { get; set; }
}
