using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Generates PDF label documents for jewelry products using QuestPDF.
/// All layout is delegated to <see cref="LabelDocumentFactory"/>.
/// </summary>
public class ThermalLabelService(
    IQRCodeService qrCodeService,
    IOptions<LabelOptions> labelOptions,
    ILogger<ThermalLabelService> logger
) : ILabelGenerationService
{
    /// <inheritdoc />
    public async Task<Result<byte[]>> GenerateLabelsAsync(
        Product[] products,
        string[] shortCodes,
        bool includePrice = false,
        LabelType labelType = LabelType.Bone,
        LabelSheetSize? sheetSize = null,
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
                    return Result.Failure<byte[]>(LabelErrors.InvalidProductInArray(i, v.Error.DeveloperMessage));

                if (string.IsNullOrWhiteSpace(shortCodes[i]))
                    return Result.Failure<byte[]>(LabelErrors.InvalidShortCodeInArray(i));
            }

            // Generate QR codes in parallel.
            var publicBaseUrl = labelOptions.Value.PublicBaseUrl.TrimEnd('/');
            var qrTasks = shortCodes
                .Select(code => qrCodeService.GenerateQRCodeAsync($"{publicBaseUrl}/p/{code}", pixelSize: 200))
                .ToArray();

            var qrResults = await Task.WhenAll(qrTasks);

            var firstFailure = qrResults.FirstOrDefault(r => r.IsFailure);
            if (firstFailure is not null)
                return Result.Failure<byte[]>(firstFailure.Error);

            var qrCodes = qrResults.Select(r => r.Value).ToArray();

            // Delegate document creation to LabelDocumentFactory.
            var document = sheetSize.HasValue
                ? LabelDocumentFactory.CreateSheet(labelType, sheetSize.Value, products, qrCodes, includePrice)
                : LabelDocumentFactory.Create(labelType, products, qrCodes, includePrice);

            var pdf = await Task.Run(() => document.GeneratePdf(), cancellationToken);

            logger.LogInformation(
                "Generated {Count} {Type} labels ({Mode})",
                products.Length,
                labelType,
                sheetSize.HasValue ? $"sheet/{sheetSize}" : "thermal"
            );

            return Result.Success(pdf);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate labels");
            return Result.Failure<byte[]>(LabelErrors.GenerationFailed);
        }
    }

    private static Result ValidateProduct(Product product)
    {
        if (product is null)
            return Result.Failure(LabelErrors.ProductNull);

        if (string.IsNullOrWhiteSpace(product.Code))
            return Result.Failure(LabelErrors.ProductCodeMissing);

        if (!Enum.IsDefined(product.Purity))
            return Result.Failure(LabelErrors.PurityMissing);

        if (product.WeightInGrams <= 0)
            return Result.Failure(LabelErrors.InvalidWeight);

        return Result.Success();
    }
}
