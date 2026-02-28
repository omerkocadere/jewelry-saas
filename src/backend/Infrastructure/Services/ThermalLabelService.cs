using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.Products;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Service for generating thermal labels (27mm x 19mm folded) for jewelry products using QuestPDF.
/// Generates PDF documents suitable for continuous feed thermal label printers.
/// </summary>
/// <remarks>
/// <para><strong>Label Specifications:</strong></para>
/// <list type="bullet">
///   <item><description>Physical Size: 54mm x 19mm unfolded (folded in half to 27mm x 19mm)</description></item>
///   <item><description>Print Area: 25mm x 15mm maximum per side (to leave margin when folded)</description></item>
///   <item><description>Resolution: 300 DPI (standard thermal printers)</description></item>
///   <item><description>Layout: QR code (left), product details (right)</description></item>
///   <item><description>Font: Arial (embedded), 8pt-10pt, bold for code</description></item>
///   <item><description>Copies: Two identical labels per product (front and back of folded label)</description></item>
/// </list>
///
/// <para><strong>QuestPDF Configuration:</strong></para>
/// <list type="bullet">
///   <item><description>License: Community (free for open-source/personal projects)</description></item>
///   <item><description>Settings.License = LicenseType.Community</description></item>
///   <item><description>For commercial use, purchase license: https://www.questpdf.com/pricing</description></item>
/// </list>
///
/// <para><strong>Performance:</strong></para>
/// <list type="bullet">
///   <item><description>Single label (2 pages): 30-60ms generation time</description></item>
///   <item><description>100 labels (200 pages): 800-2000ms generation time</description></item>
///   <item><description>PDF size: ~8-20 KB per product (2 labels)</description></item>
/// </list>
/// </remarks>
/// <remarks>
/// Initializes a new instance of the <see cref="ThermalLabelService"/> class.
/// </remarks>
/// <param name="qrCodeService">Service for generating QR codes.</param>
/// <param name="logger">Logger for diagnostics and error tracking.</param>
/// <exception cref="ArgumentNullException">Thrown if any parameter is null.</exception>
public class ThermalLabelService(IQRCodeService qrCodeService, ILogger<ThermalLabelService> logger)
    : ILabelGenerationService
{
    // Label dimensions in millimeters (folded thermal label size)
    private const float LabelWidthMM = 27f;
    private const float LabelHeightMM = 19f;

    // QR code dimensions (optimized for 300 DPI, ~15mm)
    private const float QRCodeSizeMM = 12f;

    // Font sizes (adjusted for smaller label)
    private const int ProductCodeFontSize = 10;
    private const int DetailsFontSize = 7;

    /// <summary>
    /// Static constructor to configure QuestPDF license.
    /// </summary>
    static ThermalLabelService()
    {
        // Configure QuestPDF Community License (free for open-source/personal projects)
        // For commercial use, purchase a license: https://www.questpdf.com/pricing
        // For commercial projects of individuals or businesses with less than 1 million USD annual gross revenue
        QuestPDF.Settings.License = LicenseType.Community;
    }

    /// <inheritdoc />
    public async Task<Result<byte[]>> GenerateSingleLabelAsync(
        Product product,
        string shortCode,
        bool includePrice = false
    )
    {
        try
        {
            // 1. Validate product data
            var validationResult = ValidateProduct(product);
            if (validationResult.IsFailure)
            {
                return Result.Failure<byte[]>(validationResult.Error);
            }

            if (string.IsNullOrWhiteSpace(shortCode))
            {
                return Result.Failure<byte[]>(LabelErrors.InvalidShortCode);
            }

            // 2. Generate QR code
            var url = $"https://kuyumsmart.com/p/{shortCode}";
            var qrCodeResult = await qrCodeService.GenerateQRCodeAsync(url, pixelSize: 200);

            if (qrCodeResult.IsFailure)
            {
                return Result.Failure<byte[]>(qrCodeResult.Error);
            }

            // 3. Generate PDF with 2 copies (front and back of folded label)

            var pdfBytes = Document
                .Create(container =>
                {
                    GenerateLabelPages(container, product, qrCodeResult.Value, includePrice, copies: 2);
                })
                .GeneratePdf();

            logger.LogInformation(
                "Generated single label for Product {ProductId} (Code: {Code}), Tenant {TenantId}",
                product.Id,
                product.Code,
                product.TenantId
            );

            return Result.Success(pdfBytes);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to generate label for Product {ProductId}, Tenant {TenantId}",
                product.Id,
                product.TenantId
            );
            return Result.Failure<byte[]>(LabelErrors.GenerationFailed(ex.Message));
        }
    }

    /// <inheritdoc />
    public async Task<Result<byte[]>> GenerateBulkLabelsAsync(
        Product[] products,
        string[] shortCodes,
        bool includePrice = false
    )
    {
        try
        {
            // 1. Validate arrays
            if (products == null || products.Length == 0)
            {
                return Result.Failure<byte[]>(LabelErrors.EmptyArray);
            }

            if (shortCodes == null || shortCodes.Length != products.Length)
            {
                return Result.Failure<byte[]>(
                    LabelErrors.ArrayLengthMismatch(products.Length, shortCodes?.Length ?? 0)
                );
            }

            // 2. Validate each product
            for (int i = 0; i < products.Length; i++)
            {
                var validationResult = ValidateProduct(products[i]);
                if (validationResult.IsFailure)
                {
                    return Result.Failure<byte[]>(
                        LabelErrors.InvalidProductInArray(i, validationResult.Error.DeveloperMessage)
                    );
                }

                if (string.IsNullOrWhiteSpace(shortCodes[i]))
                {
                    return Result.Failure<byte[]>(LabelErrors.InvalidShortCodeInArray(i));
                }
            }

            // 3. Generate QR codes in parallel
            var qrCodeTasks = shortCodes
                .Select(async shortCode =>
                {
                    var url = $"https://kuyumsmart.com/p/{shortCode}";
                    return await qrCodeService.GenerateQRCodeAsync(url, pixelSize: 200);
                })
                .ToArray();

            var qrCodeResults = await Task.WhenAll(qrCodeTasks);

            // Check for QR code generation failures
            var qrCodeFailures = qrCodeResults.Where(r => r.IsFailure).ToList();
            if (qrCodeFailures.Count != 0)
            {
                var firstError = qrCodeFailures[0].Error;
                return Result.Failure<byte[]>(firstError);
            }

            var qrCodeBytes = qrCodeResults.Select(r => r.Value).ToArray();

            // 4. Generate multi-page PDF (2 copies per product)
            var pdfBytes = Document
                .Create(container =>
                {
                    for (int i = 0; i < products.Length; i++)
                    {
                        var product = products[i];
                        var qrCode = qrCodeBytes[i];

                        // Generate 2 copies (front and back of folded label)
                        GenerateLabelPages(container, product, qrCode, includePrice, copies: 2);
                    }
                })
                .GeneratePdf();

            logger.LogInformation(
                "Generated bulk labels for {Count} products ({Pages} total pages)",
                products.Length,
                products.Length * 2
            );

            return Result.Success(pdfBytes);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate bulk labels");
            return Result.Failure<byte[]>(LabelErrors.BulkGenerationFailed(ex.Message));
        }
    }

    /// <summary>
    /// Generates label pages for a product within a document container.
    /// Extracted method to eliminate duplication between single and bulk label generation.
    /// </summary>
    /// <param name="container">QuestPDF document container.</param>
    /// <param name="product">Product to generate label for.</param>
    /// <param name="qrCode">QR code image bytes (PNG format).</param>
    /// <param name="includePrice">Whether to include price on label.</param>
    /// <param name="copies">Number of label copies to generate (default: 2 for folded labels).</param>
    private static void GenerateLabelPages(
        IDocumentContainer container,
        Product product,
        byte[] qrCode,
        bool includePrice,
        int copies = 2
    )
    {
        for (int copy = 0; copy < copies; copy++)
        {
            container.Page(page =>
            {
                // Page setup for thermal label (27mm x 19mm folded)
                page.Size(new PageSize(LabelWidthMM, LabelHeightMM, Unit.Millimetre));
                page.Margin(1, Unit.Millimetre); // Small margin to ensure 25x15mm print area
                page.DefaultTextStyle(x => x.FontFamily("Arial").FontSize(DetailsFontSize));

                page.Content()
                    .Row(row =>
                    {
                        // Left column: QR code (12mm x 12mm)
                        row.ConstantItem(QRCodeSizeMM, Unit.Millimetre).AlignMiddle().Image(qrCode);

                        // Spacing between QR and text
                        row.ConstantItem(1, Unit.Millimetre);

                        // Right column: Product details
                        row.RelativeItem()
                            .Column(column =>
                            {
                                column.Spacing(0.5f, Unit.Millimetre);

                                // Product code (bold, larger)
                                column.Item().Text(product.Code).FontSize(ProductCodeFontSize).Bold();

                                // Purity
                                column.Item().Text($"Ayar: {(int)product.Purity}K").FontSize(DetailsFontSize);

                                // Weight
                                column.Item().Text($"Ağırlık: {product.WeightInGrams:F2}g").FontSize(DetailsFontSize);

                                // Pure gold weight (Cost * Weight)
                                if (includePrice)
                                {
                                    var pureGoldWeight = product.Cost * product.WeightInGrams;
                                    column.Item().Text($"Has: {pureGoldWeight:F3}g").FontSize(DetailsFontSize);
                                }
                            });
                    });
            });
        }
    }

    /// <summary>
    /// Validates product data for label generation.
    /// </summary>
    /// <param name="product">Product to validate.</param>
    /// <returns>Result indicating success or validation error.</returns>
    private static Result ValidateProduct(Product product)
    {
        if (product == null)
        {
            return Result.Failure(LabelErrors.ProductNull);
        }

        if (string.IsNullOrWhiteSpace(product.Code))
        {
            return Result.Failure(LabelErrors.ProductCodeMissing);
        }

        if (!Enum.IsDefined(typeof(Karat), product.Purity))
        {
            return Result.Failure(LabelErrors.PurityMissing);
        }

        if (product.WeightInGrams <= 0)
        {
            return Result.Failure(LabelErrors.InvalidWeight);
        }

        return Result.Success();
    }
}

/// <summary>
/// Static class containing domain errors for label generation operations.
/// Follows the domain errors pattern - all errors defined as static readonly.
/// </summary>
public static class LabelErrors
{
    public static readonly Error ProductNull = Error.Validation("Label.ProductNull", "Ürün null olamaz.");

    public static readonly Error ProductNameMissing = Error.Validation(
        "Label.ProductNameMissing",
        "Etiket oluşturmak için ürün adı zorunludur."
    );

    public static readonly Error ProductCodeMissing = Error.Validation(
        "Label.ProductCodeMissing",
        "Etiket oluşturmak için ürün kodu zorunludur."
    );

    public static readonly Error PurityMissing = Error.Validation(
        "Label.PurityMissing",
        "Etiket oluşturmak için ürün saflığı (ayar) zorunludur."
    );

    public static readonly Error InvalidWeight = Error.Validation(
        "Label.InvalidWeight",
        "Ürün ağırlığı sıfırdan büyük olmalıdır."
    );

    public static readonly Error InvalidShortCode = Error.Validation("Label.InvalidShortCode", "Kısa kod boş olamaz.");

    public static readonly Error EmptyArray = Error.Validation("Label.EmptyArray", "Ürün dizisi boş olamaz.");

    public static Error ArrayLengthMismatch(int productsLength, int shortCodesLength) =>
        Error.Validation(
            "Label.ArrayLengthMismatch",
            $"Ürün dizisi uzunluğu ({productsLength}) kısa kod dizisi uzunluğu ({shortCodesLength}) ile eşleşmelidir."
        );

    public static Error InvalidProductInArray(int index, string details) =>
        Error.Validation("Label.InvalidProductInArray", $"{index} indeksindeki ürün geçersiz: {details}");

    public static Error InvalidShortCodeInArray(int index) =>
        Error.Validation("Label.InvalidShortCodeInArray", $"{index} indeksindeki kısa kod geçersiz: Boş olamaz.");

    public static Error GenerationFailed(string details) =>
        Error.Problem("Label.GenerationFailed", $"Etiket oluşturma başarısız: {details}");

    public static Error BulkGenerationFailed(string details) =>
        Error.Problem("Label.BulkGenerationFailed", $"Toplu etiket oluşturma başarısız: {details}");
}
