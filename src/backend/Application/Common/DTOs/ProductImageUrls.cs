namespace KuyumSmart.Application.Common.DTOs;

/// <summary>
/// Public display URLs for all 4 size variants of a product image. Produced by
/// <see cref="ICloudFrontSigningService"/> (signed CloudFront URLs in production, direct S3 in dev)
/// and consumed across product, transfer, and inventory-scan queries.
/// </summary>
/// <remarks>
/// Named properties (rather than a variant-keyed map) because this record is serialized to the SPA.
/// Callers that need exactly one variant should sign that key directly via
/// <c>ICloudFrontSigningService.GetSignedUrl</c> instead of building all four and discarding three.
/// Pixel caps are set by <c>ProductImageService</c>; keep these docs in step with it.
/// </remarks>
public record ProductImageUrls
{
    /// <summary>Max 160px longest-side. For list view thumbnails.</summary>
    public required string Small { get; init; }

    /// <summary>Max 640px longest-side. For product cards and gallery thumbnails.</summary>
    public required string Medium { get; init; }

    /// <summary>Max 1600px longest-side. For detail pages and the RFID handheld.</summary>
    public required string Large { get; init; }

    /// <summary>WebP source (max 2048px, EXIF stripped). For AI processing, data export, and downloads.</summary>
    public required string Source { get; init; }
}
