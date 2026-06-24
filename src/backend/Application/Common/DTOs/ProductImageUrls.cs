namespace KuyumSmart.Application.Common.DTOs;

/// <summary>
/// Public display URLs for all 4 size variants of a product image. Produced by
/// <see cref="ICloudFrontSigningService"/> (signed CloudFront URLs in production, direct S3 in dev)
/// and consumed across product, transfer, and inventory-scan queries.
/// </summary>
public record ProductImageUrls
{
    /// <summary>Max 100px longest-side. For list view thumbnails.</summary>
    public required string Small { get; init; }

    /// <summary>Max 400px longest-side. For product cards and gallery thumbnails.</summary>
    public required string Medium { get; init; }

    /// <summary>Max 800px longest-side. For detail pages.</summary>
    public required string Large { get; init; }

    /// <summary>WebP source (max 2048px, EXIF stripped). For AI processing, data export, and downloads.</summary>
    public required string Source { get; init; }
}
