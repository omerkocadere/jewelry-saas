namespace KuyumSmart.Domain.Products;

/// <summary>
/// The stored renditions of a product image. Every image is uploaded as all four; a stored
/// <c>ProductImage.ImageKey</c> is a key <i>prefix</i>, and appending a variant's
/// <see cref="ProductImageVariantExtensions.Suffix"/> yields the exact object key.
/// </summary>
/// <remarks>
/// Single source of truth for the variant set, deliberately in Domain rather than Infrastructure:
/// the encode/upload path, the delete sweep, URL signing, and the public image endpoint all derive
/// from this one enum, so a new or renamed variant is a single edit. Pixel caps and WebP quality are
/// an encoding concern and stay with <c>ProductImageService</c>.
/// </remarks>
public enum ProductImageVariant
{
    /// <summary>160 px longest side — table and gallery thumbnails.</summary>
    Small,

    /// <summary>640 px longest side — grid cards, zoom preview, handheld detail view.</summary>
    Medium,

    /// <summary>1600 px longest side — detail-page main image and the RFID handheld's full-screen view.</summary>
    Large,

    /// <summary>
    /// 2048 px archival master (EXIF stripped). For AI processing, export, and downloads.
    /// Never served to an anonymous caller — see the public image endpoint's validator.
    /// </summary>
    Source,
}

public static class ProductImageVariantExtensions
{
    /// <summary>
    /// Resolves a client-supplied size name to a variant that may be served. Names only,
    /// case-insensitive; null/blank yields <see cref="ProductImageVariant.Medium"/>.
    /// </summary>
    /// <remarks>
    /// Deliberately not <c>Enum.TryParse</c>: that also accepts numeric strings — "3" would resolve to
    /// <see cref="ProductImageVariant.Source"/> and "99" would succeed as an undefined member — and it
    /// accepts the name "Source". Neither is something a client may ask for, so the accepted set is
    /// spelled out here and everything else is one uniform failure.
    /// </remarks>
    public static bool TryParseServable(string? value, out ProductImageVariant variant)
    {
        bool parsed;
        (variant, parsed) = value?.Trim().ToLowerInvariant() switch
        {
            null or "" => (ProductImageVariant.Medium, true),
            "small" => (ProductImageVariant.Small, true),
            "medium" => (ProductImageVariant.Medium, true),
            "large" => (ProductImageVariant.Large, true),
            _ => (ProductImageVariant.Medium, false),
        };
        return parsed;
    }

    /// <summary>Object-key suffix for this variant, appended to a <c>ProductImage.ImageKey</c> prefix.</summary>
    public static string Suffix(this ProductImageVariant variant) =>
        variant switch
        {
            ProductImageVariant.Small => "_small.webp",
            ProductImageVariant.Medium => "_medium.webp",
            ProductImageVariant.Large => "_large.webp",
            ProductImageVariant.Source => "_source.webp",
            _ => throw new ArgumentOutOfRangeException(nameof(variant)),
        };
}
