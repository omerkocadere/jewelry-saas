namespace KuyumSmart.Infrastructure.Services.QRCode;

internal static class QRCodeErrors
{
    public static readonly Error EmptyUrl = Error.Validation("QRCode.EmptyUrl", "URL cannot be empty.");

    public static Error UrlTooLong(int maxLength) =>
        Error.Validation("QRCode.UrlTooLong", $"URL exceeds the {maxLength} byte limit.");

    public static Error GenerationFailed(string details) =>
        Error.Failure("QRCode.GenerationFailed", $"QR code generation failed: {details}");
}
