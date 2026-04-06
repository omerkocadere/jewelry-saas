namespace KuyumSmart.Infrastructure.Services.QRCode;

internal static class QRCodeErrors
{
    public static readonly Error EmptyUrl = Error.Validation("QRCode.Generate.EmptyUrl", "URL cannot be empty.");

    public static readonly Error InvalidPixelSize = Error.Validation(
        "QRCode.Generate.InvalidPixelSize",
        "Pixel size must be greater than zero."
    );

    public static Error UrlTooLong(int maxLength) =>
        Error.Validation("QRCode.Generate.UrlTooLong", $"URL exceeds the {maxLength} byte limit.", maxLength);

    // Details omitted intentionally — ex.Message can expose library internals, file paths, or native library names.
    // The full exception is captured by logger.LogError at the call site.
    public static readonly Error GenerationFailed = Error.Failure(
        "QRCode.Generate.Failed",
        "QR code generation failed. Please try again."
    );
}
