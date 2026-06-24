namespace KuyumSmart.Infrastructure.Services.Images;

/// <summary>
/// The 4 stored image variants per product image. Single source of truth for the suffix scheme shared by
/// upload/delete (<see cref="Products.ProductImageService"/>) and URL resolution
/// (<see cref="CloudFront.CloudFrontSigningService"/>).
/// </summary>
public static class ImageVariantSuffixes
{
    public const string Small = "_small.webp";
    public const string Medium = "_medium.webp";
    public const string Large = "_large.webp";
    public const string Source = "_source.webp";

    public static readonly string[] All = [Small, Medium, Large, Source];
}
