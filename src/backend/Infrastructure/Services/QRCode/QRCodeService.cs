using KuyumSmart.Application.Common.Interfaces;
using QRCoder;

namespace KuyumSmart.Infrastructure.Services.QRCode;

/// <summary>
/// Service for generating QR codes as PNG images using the QRCoder library.
/// Thread-safe, stateless service optimized for thermal label printing.
/// </summary>
/// <remarks>
/// <para><strong>Architecture:</strong></para>
/// <list type="bullet">
///   <item><description>Uses QRCoder library (https://github.com/codebude/QRCoder)</description></item>
///   <item><description>Generates PNG byte arrays for embedding in PDF labels</description></item>
///   <item><description>Error correction level: L (7% recovery) — fewer modules produce larger, bolder squares for thermal printing</description></item>
///   <item><description>Stateless design: No instance state, safe for concurrent use</description></item>
/// </list>
///
/// <para><strong>QR Code Specifications:</strong></para>
/// <list type="bullet">
///   <item><description>Target size: 600px → actual ~580px for typical product URLs (ECCLevel.L, version 3, 29 modules × ppm 20)</description></item>
///   <item><description>Format: PNG (lossless, supports transparency)</description></item>
///   <item><description>Error correction: L (7% recovery) — fewer modules → larger, bolder squares on small jewelry labels</description></item>
///   <item><description>Max URL length: 2953 UTF-8 bytes (Version 40, ECCLevel.L)</description></item>
/// </list>
///
/// <para><strong>Performance:</strong></para>
/// <list type="bullet">
///   <item><description>Generation time: 5-15ms per QR code</description></item>
///   <item><description>PNG size: 1-3 KB depending on URL complexity</description></item>
///   <item><description>Memory usage: ~10-50 KB per generation (transient)</description></item>
///   <item><description>Thread-safe: QRCodeGenerator is stateless</description></item>
/// </list>
///
/// <para><strong>Thermal Printing Guidelines:</strong></para>
/// <list type="bullet">
///   <item><description>600px (default): safe buffer for both 300 DPI (2:1 downscale, clean) and 600 DPI (≈1:1, negligible upscale) printers</description></item>
///   <item><description>ppm is derived as pixelSize ÷ module count (no artificial upper cap); QRCoder has no ppm limit</description></item>
///   <item><description>For the standard product URL (~50 chars, version 3, 29 modules): ppm = 600/29 = 20, output ≈ 580px</description></item>
///   <item><description>For shorter URLs fewer modules → higher ppm → larger actual PNG — automatically benefits from the same pixelSize input</description></item>
/// </list>
/// </remarks>
/// <remarks>
/// Initializes a new instance of the <see cref="QRCodeService"/> class.
/// </remarks>
/// <param name="logger">Logger for diagnostics and error tracking.</param>
/// <exception cref="ArgumentNullException">Thrown if logger is null.</exception>
public partial class QRCodeService(ILogger<QRCodeService> logger) : IQRCodeService
{
    // QR code capacity limits: Version 40, ECCLevel.L (7% correction) — binary mode maximum.
    // ECCLevel.L: 2953 bytes. ECCLevel.M would reduce this to 2331.
    private const int MaxUrlLength = 2953;

    /// <inheritdoc />
    public Task<Result<byte[]>> GenerateQRCodeAsync(string url, int pixelSize = 600)
    {
        try
        {
            // 1. Validate inputs
            if (string.IsNullOrWhiteSpace(url))
            {
                return Task.FromResult(Result.Failure<byte[]>(QRCodeErrors.EmptyUrl));
            }

            if (pixelSize <= 0)
            {
                return Task.FromResult(Result.Failure<byte[]>(QRCodeErrors.InvalidPixelSize));
            }

            // 2. Check URL length (QR codes have capacity limits — measured in UTF-8 bytes, not chars)
            if (System.Text.Encoding.UTF8.GetByteCount(url) > MaxUrlLength)
            {
                return Task.FromResult(Result.Failure<byte[]>(QRCodeErrors.UrlTooLong(MaxUrlLength)));
            }

            // 3. Generate QR code data
            // ECCLevel.L (7% correction): fewer modules than M/Q/H → larger, bolder squares
            // that thermal printers can reproduce more faithfully on small jewelry labels.
            using var qrGenerator = new QRCodeGenerator();
            using var qrCodeData = qrGenerator.CreateQrCode(url, QRCodeGenerator.ECCLevel.L);

            // 4. Create PNG byte array — derive pixels-per-module from the actual matrix dimension
            // so the output resolution scales correctly regardless of QR version or ECC level.
            // No upper cap: QRCoder accepts any ppm ≥ 1. The former Math.Clamp(..., 1, 20) was an
            // arbitrary internal limit — shorter URLs produce fewer modules and benefit from higher ppm.
            var ppm = Math.Max(1, pixelSize / qrCodeData.ModuleMatrix.Count);
            using var qrCode = new PngByteQRCode(qrCodeData);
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
