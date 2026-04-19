using KuyumSmart.Application.Common.Interfaces;
using QRCoder;

namespace KuyumSmart.Infrastructure.Services.QRCode;

/// <summary>
/// Generates QR codes as PNG byte arrays for embedding in jewelry label PDFs.
/// ECCLevel.L (7% recovery) — fewer modules → larger, bolder squares on small thermal labels.
/// </summary>
public partial class QRCodeService(ILogger<QRCodeService> logger) : IQRCodeService
{
    // Version 40, ECCLevel.L binary-mode maximum.
    private const int MaxUrlLength = 2953;

    /// <inheritdoc />
    public Task<Result<byte[]>> GenerateQRCodeAsync(string url, int pixelSize = 600)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(url))
                return Task.FromResult(Result.Failure<byte[]>(QRCodeErrors.EmptyUrl));

            if (pixelSize <= 0)
                return Task.FromResult(Result.Failure<byte[]>(QRCodeErrors.InvalidPixelSize));

            // QR capacity is measured in UTF-8 bytes, not chars.
            if (System.Text.Encoding.UTF8.GetByteCount(url) > MaxUrlLength)
                return Task.FromResult(Result.Failure<byte[]>(QRCodeErrors.UrlTooLong(MaxUrlLength)));

            using var qrGenerator = new QRCodeGenerator();
            using var qrCodeData = qrGenerator.CreateQrCode(url, QRCodeGenerator.ECCLevel.L);

            // ppm scales with actual module count so resolution is correct regardless of QR version.
            var ppm = Math.Max(1, pixelSize / qrCodeData.ModuleMatrix.Count);
            using var qrCode = new PngByteQRCode(qrCodeData);
            // drawQuietZones: false — quiet zone is provided by the 1 mm label layout margins,
            // so all modules fill the full 11 mm QR slot for bolder print quality.
            var pngBytes = qrCode.GetGraphic(pixelsPerModule: ppm, drawQuietZones: false);

            LogQRCodeGenerated(url, pixelSize, qrCodeData.ModuleMatrix.Count, ppm, pngBytes.Length);

            return Task.FromResult(Result.Success(pngBytes));
        }
        catch (Exception ex)
        {
            LogQRCodeGenerationFailed(ex, url);
            return Task.FromResult(Result.Failure<byte[]>(QRCodeErrors.GenerationFailed));
        }
    }

    [LoggerMessage(
        LogLevel.Trace,
        "Generated QR code for URL: {Url} (Size: {Size}px, Modules: {Modules}, PPM: {PPM}, PNG: {PngSize} bytes)"
    )]
    private partial void LogQRCodeGenerated(string url, int size, int modules, int ppm, int pngSize);

    [LoggerMessage(LogLevel.Error, "Failed to generate QR code for URL: {Url}")]
    private partial void LogQRCodeGenerationFailed(Exception exception, string url);
}
