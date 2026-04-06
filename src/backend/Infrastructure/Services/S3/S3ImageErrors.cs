namespace KuyumSmart.Infrastructure.Services.S3;

internal static class S3ImageErrors
{
    public static readonly Error InvalidFormat = Error.Validation(
        "Image.InvalidFormat",
        "Invalid image format. Only JPEG, PNG, and WebP are supported."
    );

    public static Error FileTooLarge(long maxSizeMB) =>
        Error.Validation("Image.FileTooLarge", $"File size exceeds the {maxSizeMB}MB limit.", maxSizeMB);

    public static Error ResolutionTooLow(int minResolution) =>
        Error.Validation(
            "Image.ResolutionTooLow",
            $"Image resolution is too low. Minimum {minResolution}x{minResolution}px required.",
            minResolution
        );

    public static Error ResolutionTooHigh(int maxResolution) =>
        Error.Validation(
            "Image.ResolutionTooHigh",
            $"Image resolution is too high. Maximum {maxResolution}x{maxResolution}px.",
            maxResolution
        );

    public static readonly Error NonSeekableStream = Error.Validation(
        "Image.NonSeekableStream",
        "Image stream must be seekable. Ensure the stream supports Length and Position."
    );

    // Details omitted intentionally — ex.Message can expose AWS ARNs, bucket names, or internal SDK details.
    // The full exception is captured by logger.LogError at the call site.
    public static readonly Error ProcessingFailed = Error.Failure(
        "Image.ProcessingFailed",
        "Image processing failed. Please try again."
    );

    public static readonly Error UploadFailed = Error.Failure(
        "Image.UploadFailed",
        "Image upload failed. Please try again."
    );

    public static readonly Error DeletionFailed = Error.Failure(
        "Image.DeletionFailed",
        "Image deletion failed. Please try again."
    );
}
