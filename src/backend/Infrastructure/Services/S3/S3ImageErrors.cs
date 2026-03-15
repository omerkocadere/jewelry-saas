namespace KuyumSmart.Infrastructure.Services.S3;

internal static class S3ImageErrors
{
    public static readonly Error InvalidFormat = Error.Validation(
        "Image.InvalidFormat",
        "Invalid image format. Only JPEG, PNG, and WebP are supported."
    );

    public static Error FileTooLarge(long maxSizeMB) =>
        Error.Validation("Image.FileTooLarge", $"File size exceeds the {maxSizeMB}MB limit.");

    public static Error ResolutionTooLow(int minResolution) =>
        Error.Validation(
            "Image.ResolutionTooLow",
            $"Image resolution is too low. Minimum {minResolution}x{minResolution}px required."
        );

    public static Error ResolutionTooHigh(int maxResolution) =>
        Error.Validation(
            "Image.ResolutionTooHigh",
            $"Image resolution is too high. Maximum {maxResolution}x{maxResolution}px."
        );

    public static Error ProcessingFailed(string details) =>
        Error.Failure("Image.ProcessingFailed", $"Image processing failed: {details}");

    public static Error UploadFailed(string details) =>
        Error.Failure("Image.UploadFailed", $"Image upload failed: {details}");

    public static Error DeletionFailed(string details) =>
        Error.Failure("Image.DeletionFailed", $"Image deletion failed: {details}");
}
