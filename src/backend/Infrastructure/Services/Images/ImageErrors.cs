namespace KuyumSmart.Infrastructure.Services.Images;

/// <summary>
/// Shared image validation/processing errors used by every image path (product images and AI Studio
/// assets). Codes are generic (<c>Image.*</c>) — not S3-specific — so they read the same regardless of
/// which service surfaces them. Localized user-facing strings live in <c>AppTranslations.*.json</c>
/// keyed by these codes; the messages here are the English <c>ILocalizer</c> fallback.
/// </summary>
internal static class ImageErrors
{
    public static readonly Error InvalidFormat = Error.Validation(
        "Image.Upload.InvalidFormat",
        "Invalid image format. Only JPEG, PNG, and WebP are supported."
    );

    public static Error FileTooLarge(long maxSizeMB) =>
        Error.Validation("Image.Upload.FileTooLarge", "File size exceeds the {0}MB limit.", maxSizeMB);

    public static Error ResolutionTooLow(int minResolution) =>
        Error.Validation(
            "Image.Upload.ResolutionTooLow",
            "Image resolution is too low. Minimum {0}x{0}px required.",
            minResolution
        );

    public static Error ResolutionTooHigh(int maxResolution) =>
        Error.Validation(
            "Image.Upload.ResolutionTooHigh",
            "Image resolution is too high. Maximum {0}x{0}px.",
            maxResolution
        );

    public static readonly Error NonSeekableStream = Error.Validation(
        "Image.Upload.NonSeekableStream",
        "Image stream must be seekable. Ensure the stream supports Length and Position."
    );

    // Details omitted intentionally — ex.Message can expose AWS ARNs, bucket names, or internal SDK details.
    // The full exception is captured by logger.LogError at the call site.
    public static readonly Error ProcessingFailed = Error.Failure(
        "Image.Process.Failed",
        "Image processing failed. Please try again."
    );

    public static readonly Error UploadFailed = Error.ServiceUnavailable(
        "Image.Upload.Failed",
        "Image upload failed. Please try again."
    );

    public static readonly Error DeletionFailed = Error.ServiceUnavailable(
        "Image.Delete.Failed",
        "Image deletion failed. Please try again."
    );
}
