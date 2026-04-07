using KuyumSmart.Application.Common;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Generates PDF label documents for jewelry products using QuestPDF.
/// All layout is delegated to <see cref="LabelDocumentFactory"/>.
/// </summary>
internal sealed partial class ThermalLabelService(
    IQRCodeService qrCodeService,
    IOptions<LabelOptions> labelOptions,
    ILogger<ThermalLabelService> logger
) : ILabelGenerationService
{
    /// <inheritdoc />
    public async Task<Result<byte[]>> GenerateLabelsAsync(
        Product[] products,
        string[] shortCodes,
        LabelType labelType = LabelType.Flag,
        LabelSheetSize sheetSize = LabelSheetSize.None,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            if (products is null or [])
                return Result.Failure<byte[]>(LabelErrors.EmptyArray);

            if (shortCodes is null || shortCodes.Length != products.Length)
                return Result.Failure<byte[]>(
                    LabelErrors.ArrayLengthMismatch(products.Length, shortCodes?.Length ?? 0)
                );

            for (int i = 0; i < products.Length; i++)
            {
                var v = ValidateProduct(products[i]);
                if (v.IsFailure)
                    return Result.Failure<byte[]>(v.Error);

                if (string.IsNullOrWhiteSpace(shortCodes[i]))
                    return Result.Failure<byte[]>(LabelErrors.InvalidShortCodeInArray(i));
            }

            // Generate QR code tasks — GenerateQRCodeAsync is synchronous (CPU-bound, Task.FromResult);
            // Task.WhenAll will complete immediately after all tasks are created.
            var publicBaseUrl = labelOptions.Value.PublicBaseUrl.TrimEnd('/');
            var qrTasks = shortCodes
                .Select(code => qrCodeService.GenerateQRCodeAsync($"{publicBaseUrl}/p/{code}", pixelSize: 600))
                .ToArray();

            var qrResults = await Task.WhenAll(qrTasks);

            var firstFailure = qrResults.FirstOrDefault(r => r.IsFailure);
            if (firstFailure is not null)
                return Result.Failure<byte[]>(firstFailure.Error);

            var qrCodes = qrResults.Select(r => r.Value).ToArray();

            // Delegate document creation to LabelDocumentFactory.
            var document =
                sheetSize != LabelSheetSize.None
                    ? LabelDocumentFactory.CreateSheet(labelType, sheetSize, products, qrCodes)
                    : LabelDocumentFactory.Create(labelType, products, qrCodes);

            var pdf = await Task.Run(() => document.GeneratePdf(), cancellationToken);

            LogLabelsGenerated(
                products.Length,
                labelType,
                sheetSize != LabelSheetSize.None ? $"sheet/{sheetSize}" : "thermal"
            );

            return Result.Success(pdf);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogLabelGenerationFailed(ex);
            return Result.Failure<byte[]>(LabelErrors.GenerationFailed);
        }
    }

    private static Result ValidateProduct(Product product)
    {
        if (product is null)
            return Result.Failure(LabelErrors.ProductNull);

        if (string.IsNullOrWhiteSpace(product.Code))
            return Result.Failure(LabelErrors.ProductCodeMissing);

        // FixedCost products do not store purity or weight — skip those checks.
        if (product.PricingMode == PricingMode.GramBased)
        {
            if (product.Purity == Karat.None)
                return Result.Failure(LabelErrors.PurityMissing);

            if (!product.Purity.IsValidFor(product.MetalType))
                return Result.Failure(LabelErrors.PurityInvalidForMetal);

            if (product.GrossWeight <= 0)
                return Result.Failure(LabelErrors.InvalidWeight);
        }

        return Result.Success();
    }

    [LoggerMessage(LogLevel.Information, "Generated {Count} {Type} labels ({Mode})")]
    private partial void LogLabelsGenerated(int count, LabelType type, string mode);

    [LoggerMessage(LogLevel.Error, "Failed to generate labels")]
    private partial void LogLabelGenerationFailed(Exception exception);
}
