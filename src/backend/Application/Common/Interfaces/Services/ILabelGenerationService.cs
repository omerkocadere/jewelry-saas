using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Generates PDF label documents for jewelry products.
/// Supports bone (70 x 10 mm) and flag (94 x 10 mm) formats,
/// either as individual thermal-printer pages or tiled on a standard paper sheet.
/// Labels always display product code and store name.
/// Karat purity and gross weight are included for <see cref="PricingMode.GramBased"/> products
/// and are omitted for <see cref="PricingMode.FixedCost"/> products.
/// No pricing or cost information is ever included on labels.
/// </summary>
public interface ILabelGenerationService
{
    /// <summary>
    /// Generates a PDF containing labels for the supplied products.
    /// </summary>
    /// <param name="products">Products to label.</param>
    /// <param name="shortCodes">Short codes in the same order as products.</param>
    /// <param name="labelType">Physical label format (Bone or Flag).</param>
    /// <param name="sheetSize">
    /// <see cref="LabelSheetSize.None"/> generates individual thermal-printer pages (one per product).
    /// Any other value lays out all labels in a grid on the requested paper size.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<byte[]>> GenerateLabelsAsync(
        Product[] products,
        string[] shortCodes,
        LabelType labelType = LabelType.Bone,
        LabelSheetSize sheetSize = LabelSheetSize.None,
        CancellationToken cancellationToken = default
    );
}
