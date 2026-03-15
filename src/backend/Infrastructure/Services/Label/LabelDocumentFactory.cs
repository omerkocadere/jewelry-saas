using System.Globalization;
using KuyumSmart.Application.Common;
using KuyumSmart.Domain.Products;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Thin factory that produces typed <see cref="IDocument"/> instances for jewelry hang-tag labels.
/// Supports <strong>Bone</strong> (70 × 10 mm) and <strong>Flag</strong> (72 × 10 mm) formats,
/// either as individual thermal-printer pages (one per product) or as a grid on standard paper.
/// </summary>
/// <remarks>
/// <para><strong>Label anatomy:</strong></para>
/// <list type="bullet">
///   <item>Bone: [Face₁ 30mm | Neck 10mm | Face₂ 30mm] — neck wraps the jewelry wire.</item>
///   <item>Flag: [ContentFace 42mm | Tail 30mm]         — tail wraps the jewelry wire.</item>
/// </list>
/// <para>Both formats share <see cref="ProductFaceComponent"/> on the outward face:
/// QR code (8 mm) + product code + karat purity + optional price.</para>
/// <para><strong>Sheet mode</strong> uses <see cref="PageSizes"/> built-in constants for
/// the page-size declaration; dimensions are converted to millimetres for grid math.</para>
/// </remarks>
public static class LabelDocumentFactory
{
    // ── Bone label: [Face₁ 30mm | Neck 10mm | Face₂ 30mm] ────────────────
    private const float BoneTotalWidthMM = 70f;
    private const float BoneFaceWidthMM = 30f;
    private const float BoneNeckWidthMM = 10f;

    // ── Flag label: [ContentFace 42mm | Tail 30mm] ────────────────────────
    private const float FlagTotalWidthMM = 72f;
    private const float FlagContentWidthMM = 42f;
    private const float FlagTailWidthMM = 30f;

    // ── Shared ────────────────────────────────────────────────────────────
    private const float LabelHeightMM = 10f;
    private const float QRCodeSizeMM = 8f;

    // ── Typography ────────────────────────────────────────────────────────
    private const int ProductCodeFontSize = 5;
    private const int DetailsFontSize = 4;
    private const int WeightFontSize = 8;
    private const int MaxLabelCodeLength = 20;

    // ── Sheet layout ──────────────────────────────────────────────────────
    private const float SheetMarginMM = 5f;
    private const float SheetGapMM = 3f;
    private const float SheetBorderWidthMM = 0.3f;

    // QuestPDF stores PageSize.Width/Height in points (1 pt = 1/72 inch).
    // Dividing by this constant converts points → millimetres for grid math.
    private const float PointsPerMM = 72f / 25.4f;

    private static readonly CultureInfo LabelCulture = CultureInfo.GetCultureInfo("tr-TR");

    // Applied via page.DefaultTextStyle() — all text inside a page inherits it.
    private static readonly TextStyle BaseStyle = TextStyle.Default.FontFamily("Arial").FontSize(DetailsFontSize);

    // ─── Public API ───────────────────────────────────────────────────────

    /// <summary>Creates a thermal document: one page per product, sized to the physical label.</summary>
    public static IDocument Create(
        LabelType labelType,
        Product[] products,
        IReadOnlyList<byte[]> qrCodes,
        bool includePrice
    )
    {
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(qrCodes);
        if (products.Length != qrCodes.Count)
            throw new ArgumentException("products and qrCodes must have the same length.", nameof(qrCodes));
        if (qrCodes.Any(q => q is null))
            throw new ArgumentException("qrCodes must not contain null elements.", nameof(qrCodes));

        return new ThermalLabelDocument(labelType, products, qrCodes, includePrice);
    }

    /// <summary>Creates a sheet document: labels arranged in a grid on standard paper.</summary>
    public static IDocument CreateSheet(
        LabelType labelType,
        LabelSheetSize sheetSize,
        Product[] products,
        IReadOnlyList<byte[]> qrCodes,
        bool includePrice
    )
    {
        if (sheetSize == LabelSheetSize.None)
            throw new ArgumentOutOfRangeException(
                nameof(sheetSize),
                sheetSize,
                "LabelSheetSize.None is not valid for sheet layout."
            );
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(qrCodes);
        if (products.Length != qrCodes.Count)
            throw new ArgumentException("products and qrCodes must have the same length.", nameof(qrCodes));
        if (qrCodes.Any(q => q is null))
            throw new ArgumentException("qrCodes must not contain null elements.", nameof(qrCodes));

        return new SheetLabelDocument(labelType, sheetSize, products, qrCodes, includePrice);
    }

    // ─── Helpers ──────────────────────────────────────────────────────────

    private static float LabelWidthFor(LabelType labelType) =>
        labelType switch
        {
            LabelType.Bone => BoneTotalWidthMM,
            LabelType.Flag => FlagTotalWidthMM,
            _ => throw new ArgumentOutOfRangeException(nameof(labelType)),
        };

    private static string FormatWeight(decimal weight) => weight.ToString("0.##", LabelCulture) + "g";

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static IComponent CreateLabelComponent(
        LabelType labelType,
        Product product,
        byte[] qrCode,
        bool includePrice
    ) =>
        labelType switch
        {
            LabelType.Bone => new BoneLabelComponent(product, qrCode, includePrice),
            LabelType.Flag => new FlagLabelComponent(product, qrCode, includePrice),
            _ => throw new ArgumentOutOfRangeException(nameof(labelType)),
        };

    // ─── Documents ────────────────────────────────────────────────────────

    /// <summary>
    /// One thermal-printer page per product; page size equals the physical label dimensions.
    /// </summary>
    private sealed class ThermalLabelDocument(
        LabelType labelType,
        Product[] products,
        IReadOnlyList<byte[]> qrCodes,
        bool includePrice
    ) : IDocument
    {
        public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

        public DocumentSettings GetSettings() => DocumentSettings.Default;

        public void Compose(IDocumentContainer container)
        {
            float widthMM = LabelWidthFor(labelType);

            foreach (var (product, qrCode) in products.Zip(qrCodes))
            {
                container.Page(page =>
                {
                    page.Size(new PageSize(widthMM, LabelHeightMM, Unit.Millimetre));
                    page.Margin(0);
                    page.DefaultTextStyle(BaseStyle);

                    page.Content().Component(CreateLabelComponent(labelType, product, qrCode, includePrice));
                });
            }
        }
    }

    /// <summary>
    /// Labels arranged in a grid on standard paper.
    /// Page size is sourced from <see cref="PageSizes"/> built-in constants.
    /// </summary>
    private sealed class SheetLabelDocument(
        LabelType labelType,
        LabelSheetSize sheetSize,
        Product[] products,
        IReadOnlyList<byte[]> qrCodes,
        bool includePrice
    ) : IDocument
    {
        public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

        public DocumentSettings GetSettings() => DocumentSettings.Default;

        public void Compose(IDocumentContainer container)
        {
            float labelWidthMM = LabelWidthFor(labelType);
            PageSize pageSize = ResolvePageSize(sheetSize);

            float usableWidthMM = pageSize.Width / PointsPerMM - 2f * SheetMarginMM;
            float usableHeightMM = pageSize.Height / PointsPerMM - 2f * SheetMarginMM;

            int cols = GridCount(usableWidthMM, labelWidthMM);
            int rows = GridCount(usableHeightMM, LabelHeightMM);

            foreach (var pageItems in products.Zip(qrCodes).Chunk(cols * rows))
            {
                container.Page(page =>
                {
                    page.Size(pageSize);
                    page.Margin(SheetMarginMM, Unit.Millimetre);
                    page.DefaultTextStyle(BaseStyle);
                    page.Content().Column(col => RenderGrid(col, pageItems, labelWidthMM, cols, rows));
                });
            }
        }

        private void RenderGrid(
            ColumnDescriptor col,
            (Product product, byte[] qrCode)[] items,
            float labelWidthMM,
            int cols,
            int rows
        )
        {
            for (int r = 0; r < rows; r++)
            {
                int rowStart = r * cols;
                if (rowStart >= items.Length)
                    break;

                if (r > 0)
                    col.Item().Height(SheetGapMM, Unit.Millimetre);

                col.Item().Row(rowDesc => RenderRow(rowDesc, items, rowStart, cols, labelWidthMM));
            }
        }

        private void RenderRow(
            RowDescriptor rowDesc,
            (Product product, byte[] qrCode)[] items,
            int rowStart,
            int cols,
            float labelWidthMM
        )
        {
            for (int c = 0; c < cols; c++)
            {
                int idx = rowStart + c;

                if (c > 0)
                    rowDesc.ConstantItem(SheetGapMM, Unit.Millimetre);

                if (idx < items.Length)
                {
                    var (product, qrCode) = items[idx];
                    rowDesc
                        .ConstantItem(labelWidthMM, Unit.Millimetre)
                        .Height(LabelHeightMM, Unit.Millimetre)
                        .Border(SheetBorderWidthMM, Unit.Millimetre)
                        .BorderColor(Colors.Grey.Darken1)
                        .Component(CreateLabelComponent(labelType, product, qrCode, includePrice));
                }
                else
                {
                    // Empty placeholder — preserves grid alignment.
                    rowDesc.ConstantItem(labelWidthMM, Unit.Millimetre).Height(LabelHeightMM, Unit.Millimetre);
                }
            }
        }

        private static PageSize ResolvePageSize(LabelSheetSize size) =>
            size switch
            {
                LabelSheetSize.A4 => PageSizes.A4,
                LabelSheetSize.A5 => PageSizes.A5,
                LabelSheetSize.Letter => PageSizes.Letter,
                _ => throw new ArgumentOutOfRangeException(nameof(size)),
            };

        private static int GridCount(float usableMM, float itemMM) =>
            Math.Max(1, (int)Math.Floor((usableMM + SheetGapMM) / (itemMM + SheetGapMM)));
    }

    // ─── Components ───────────────────────────────────────────────────────

    /// <summary>
    /// Bone label: [Face₁ (ProductFace 30mm) | Neck blank (10mm) | Face₂ weight+code (30mm)]
    /// </summary>
    private sealed class BoneLabelComponent(Product product, byte[] qrCode, bool includePrice) : IComponent
    {
        public void Compose(IContainer container)
        {
            container.Row(row =>
            {
                // Face₁ — shared product face with QR code.
                row.ConstantItem(BoneFaceWidthMM, Unit.Millimetre)
                    .Component(new ProductFaceComponent(product, qrCode, includePrice));

                // Neck — intentionally blank; the fold zone that wraps the jewelry wire.
                row.ConstantItem(BoneNeckWidthMM, Unit.Millimetre);

                // Face₂ — large weight for quick identification at a glance.
                // Content is right-aligned so it sits at the outer edge of the label.
                row.ConstantItem(BoneFaceWidthMM, Unit.Millimetre)
                    .Padding(1f, Unit.Millimetre)
                    .Column(col =>
                    {
                        col.Item()
                            .AlignRight()
                            .Text(FormatWeight(product.WeightInGrams))
                            .Style(BaseStyle.FontSize(WeightFontSize).Bold());

                        col.Item()
                            .AlignRight()
                            .Text(Truncate(product.Code, MaxLabelCodeLength))
                            .Style(BaseStyle.FontSize(ProductCodeFontSize));
                    });
            });
        }
    }

    /// <summary>
    /// Flag label: [ContentFace (ProductFace 42mm) | Tail rotated 90° (30mm)]
    /// The tail is rotated left so text reads bottom-to-top when hanging on the jewelry wire.
    /// </summary>
    private sealed class FlagLabelComponent(Product product, byte[] qrCode, bool includePrice) : IComponent
    {
        public void Compose(IContainer container)
        {
            container.Row(row =>
            {
                // ContentFace — shared product face with QR code.
                row.ConstantItem(FlagContentWidthMM, Unit.Millimetre)
                    .Component(new ProductFaceComponent(product, qrCode, includePrice));

                // Tail — rotated so it wraps the wire and reads vertically when hanging.
                // Content is right-aligned (= outer edge after RotateLeft).
                row.ConstantItem(FlagTailWidthMM, Unit.Millimetre)
                    .RotateLeft()
                    .AlignCenter()
                    .AlignMiddle()
                    .Padding(1f, Unit.Millimetre)
                    .Column(col =>
                    {
                        col.Item()
                            .AlignRight()
                            .Text(Truncate(product.Code, MaxLabelCodeLength))
                            .Style(BaseStyle.FontSize(ProductCodeFontSize).Bold());

                        col.Item()
                            .AlignRight()
                            .Text(FormatWeight(product.WeightInGrams))
                            .Style(BaseStyle.FontSize(DetailsFontSize));
                    });
            });
        }
    }

    /// <summary>
    /// Shared outward face used by both <see cref="BoneLabelComponent"/> (Face₁)
    /// and <see cref="FlagLabelComponent"/> (ContentFace):
    /// QR code (8 mm) | product code | karat | optional has weight.
    /// </summary>
    private sealed class ProductFaceComponent(Product product, byte[] qrCode, bool includePrice) : IComponent
    {
        public void Compose(IContainer container)
        {
            container
                .Padding(0.5f, Unit.Millimetre)
                .Row(row =>
                {
                    row.ConstantItem(QRCodeSizeMM, Unit.Millimetre).AlignMiddle().Image(qrCode);

                    row.ConstantItem(1f, Unit.Millimetre); // gap between QR and text

                    row.RelativeItem()
                        .AlignMiddle()
                        .Column(col =>
                        {
                            col.Item()
                                .Text(Truncate(product.Code, MaxLabelCodeLength))
                                .Style(BaseStyle.FontSize(ProductCodeFontSize).Bold());

                            col.Item().Text($"{(int)product.Purity}K").Style(BaseStyle.FontSize(DetailsFontSize));

                            if (includePrice && product.Cost > 0)
                            {
                                // product.Cost is the gold fineness coefficient (0-1, e.g. 0.585 for 14K).
                                // Pure gold weight = fineness x total weight; displayed as "Has" on the label.
                                var hasWeight = product.Cost * product.WeightInGrams;
                                col.Item()
                                    .Text(hasWeight.ToString("0.###", LabelCulture) + "g")
                                    .Style(BaseStyle.FontSize(DetailsFontSize));
                            }
                        });
                });
        }
    }
}
