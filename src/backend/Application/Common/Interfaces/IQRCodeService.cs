namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Service for generating QR codes as PNG images for product labels and URLs.
/// QR codes encode short URLs pointing to product detail pages.
/// </summary>
/// <remarks>
/// <para><strong>Purpose:</strong></para>
/// <list type="bullet">
///   <item><description>Generate QR codes for 50mm x 30mm thermal labels (15mm x 15mm QR code)</description></item>
///   <item><description>Encode public product URLs: https://kuyumsmart.com/p/{shortCode}</description></item>
///   <item><description>Output PNG byte array for embedding in thermal labels (QuestPDF)</description></item>
///   <item><description>Used by ThermalLabelService (ILabelGenerationService) for label generation</description></item>
/// </list>
///
/// <para><strong>QR Code Specifications:</strong></para>
/// <list type="bullet">
///   <item><description>Size: 15mm x 15mm (approximately 177 pixels at 300 DPI)</description></item>
///   <item><description>Format: PNG (lossless, supports transparency)</description></item>
///   <item><description>Error correction: M (15% recovery) - balance between size and reliability</description></item>
///   <item><description>Module size: 10-20 pixels per module for crisp thermal printing</description></item>
/// </list>
///
/// <para><strong>Usage Flow:</strong></para>
/// <code>
/// // 1. Generate short code
/// var shortCode = shortCodeService.Encode(tenantId, productId); // "AB12CD"
/// 
/// // 2. Build full URL
/// var url = $"https://kuyumsmart.com/p/{shortCode}";
/// 
/// // 3. Generate QR code
/// var qrCodeBytes = await qrCodeService.GenerateQRCodeAsync(url, pixelSize: 200);
/// 
/// // 4. Embed in thermal label (QuestPDF)
/// container.Image(qrCodeBytes);
/// </code>
///
/// <para><strong>Performance:</strong></para>
/// <list type="bullet">
///   <item><description>Generation time: 5-15ms per QR code (negligible overhead)</description></item>
///   <item><description>PNG size: 1-3 KB depending on URL complexity and pixel size</description></item>
///   <item><description>Memory usage: ~10-50 KB per generation (transient, GC-friendly)</description></item>
///   <item><description>Thread-safe: Stateless service, safe for concurrent use</description></item>
/// </list>
///
/// <para><strong>Error Handling:</strong></para>
/// <list type="bullet">
///   <item><description>URL too long → Error.Validation("QRCode.UrlTooLong") - QR codes have max ~2953 bytes (Version 40, Level M)</description></item>
///   <item><description>Invalid pixel size → ArgumentException (must be > 0)</description></item>
///   <item><description>Generation failure → Error.Problem("QRCode.GenerationFailed")</description></item>
/// </list>
///
/// <para><strong>Implementation Library:</strong></para>
/// Uses QRCoder (https://github.com/codebude/QRCoder) - popular .NET QR code library:
/// <list type="bullet">
///   <item><description>Lightweight, no native dependencies</description></item>
///   <item><description>Supports PNG, SVG, ASCII output</description></item>
///   <item><description>MIT license (commercial-friendly)</description></item>
///   <item><description>NuGet: QRCoder (latest stable version)</description></item>
/// </list>
/// </remarks>
public interface IQRCodeService
{
    /// <summary>
    /// Generates a QR code as a PNG byte array from a URL.
    /// </summary>
    /// <param name="url">
    /// The URL to encode in the QR code. 
    /// Example: "https://kuyumsmart.com/p/AB12CD"
    /// </param>
    /// <param name="pixelSize">
    /// The size of the QR code in pixels (square). 
    /// Default: 200 pixels (~15mm at 300 DPI for thermal printing).
    /// Recommended range: 100-400 pixels depending on print resolution.
    /// </param>
    /// <param name="cancellationToken">Cancellation token for async operations.</param>
    /// <returns>
    /// A Result containing PNG byte array on success, or an error on failure.
    /// PNG can be directly embedded in PDF documents or saved to file.
    /// </returns>
    /// <remarks>
    /// <para><strong>Pixel Size Guidelines:</strong></para>
    /// <list type="bullet">
    ///   <item><description>100px: Low-res thermal printers (203 DPI)</description></item>
    ///   <item><description>200px: Standard thermal printers (300 DPI) - RECOMMENDED</description></item>
    ///   <item><description>300px: High-res thermal printers (600 DPI)</description></item>
    ///   <item><description>400px: Offset/laser printing</description></item>
    /// </list>
    ///
    /// <para><strong>Error Scenarios:</strong></para>
    /// <list type="bullet">
    ///   <item><description>URL exceeds QR code capacity (~2953 bytes, Version 40, Level M)</description></item>
    ///   <item><description>pixelSize &lt;= 0 → ArgumentException</description></item>
    ///   <item><description>Internal generation failure → Error.Problem</description></item>
    /// </list>
    ///
    /// <para><strong>Thread Safety:</strong></para>
    /// This method is thread-safe. The service is stateless and can handle concurrent requests.
    ///
    /// <para><strong>Performance:</strong></para>
    /// Generation time: 5-15ms. Safe to call synchronously in most contexts.
    /// For bulk label generation (100+ labels), consider parallel processing.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown if pixelSize &lt;= 0.</exception>
    Task<Result<byte[]>> GenerateQRCodeAsync(
        string url,
        int pixelSize = 200,
        CancellationToken cancellationToken = default);
}
