using System.Globalization;
using KuyumSmart.Application.Common;
using KuyumSmart.Domain.Products;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Thin factory that produces typed <see cref="IDocument"/> instances for jewelry hang-tag labels.
/// Supports <strong>Bone</strong> (70 × 10 mm) and <strong>Flag</strong> (94 × 10 mm) formats,
/// either as individual thermal-printer pages (one per product) or as a grid on standard paper.
/// </summary>
/// <remarks>
/// <para><strong>Label anatomy:</strong></para>
/// <list type="bullet">
///   <item>Bone: [Face₁ 30mm | Neck 10mm | Face₂ 30mm]                        — neck wraps the jewelry wire.</item>
///   <item>Flag: [Face₁ (ProductFace) 27mm | Face₂ weight+code 27mm | Neck 40mm] — neck wraps the jewelry wire.</item>
/// </list>
/// <para>Labels always display: product code and store name.
/// For <see cref="PricingMode.GramBased"/> products, karat purity and gross weight are also shown.
/// <see cref="PricingMode.FixedCost"/> products omit purity and weight — these fields are not stored.
/// No pricing or cost information is ever included.</para>
/// <para><strong>Sheet mode</strong> uses <see cref="PageSizes"/> built-in constants for
/// the page-size declaration; dimensions are converted to millimetres for grid math.</para>
/// </remarks>
public static class LabelDocumentFactory
{
    // ── Bone label: [Face₁ 30mm | Neck 10mm | Face₂ 30mm] ────────────────
    private const float BoneTotalWidthMM = 70f;
    private const float BoneFaceWidthMM = 30f;
    private const float BoneNeckWidthMM = 10f;

    // ── Flag label: [Face₁ 27mm | Face₂ weight+code 27mm | Neck 40mm] ────
    private const float FlagTotalWidthMM = 94f;
    private const float FlagFace1WidthMM = 27f;
    private const float FlagFace2WidthMM = 27f;
    private const float FlagNeckWidthMM = 40f;

    // ── Shared ────────────────────────────────────────────────────────────
    private const float BoneLabelHeightMM = 10f;
    private const float FlagLabelHeightMM = 14f;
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
    public static IDocument Create(LabelType labelType, Product[] products, IReadOnlyList<byte[]> qrCodes)
    {
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(qrCodes);
        if (products.Length != qrCodes.Count)
            throw new ArgumentException("products and qrCodes must have the same length.", nameof(qrCodes));
        if (qrCodes.Any(q => q is null))
            throw new ArgumentException("qrCodes must not contain null elements.", nameof(qrCodes));

        return new ThermalLabelDocument(labelType, products, qrCodes);
    }

    /// <summary>Creates a sheet document: labels arranged in a grid on standard paper.</summary>
    public static IDocument CreateSheet(
        LabelType labelType,
        LabelSheetSize sheetSize,
        Product[] products,
        IReadOnlyList<byte[]> qrCodes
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

        return new SheetLabelDocument(labelType, sheetSize, products, qrCodes);
    }

    // ─── Helpers ──────────────────────────────────────────────────────────

    private static float LabelWidthFor(LabelType labelType) =>
        labelType switch
        {
            LabelType.Bone => BoneTotalWidthMM,
            LabelType.Flag => FlagTotalWidthMM,
            _ => throw new ArgumentOutOfRangeException(nameof(labelType)),
        };

    private static float LabelHeightFor(LabelType labelType) =>
        labelType switch
        {
            LabelType.Bone => BoneLabelHeightMM,
            LabelType.Flag => FlagLabelHeightMM,
            _ => throw new ArgumentOutOfRangeException(nameof(labelType)),
        };

    private static string FormatWeight(decimal weight) => weight.ToString("0.##", LabelCulture) + "g";

    /// <summary>
    /// Formats purity for physical jewelry labels.
    /// Gold: "14K (585)" — international karat notation.
    /// Silver: "925" — millesimal fineness, internationally understood.
    /// </summary>
    private static string FormatPurityForLabel(Karat purity) => KaratFineness.GetDisplayString(purity);

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static IComponent CreateLabelComponent(LabelType labelType, Product product, byte[] qrCode) =>
        labelType switch
        {
            LabelType.Bone => new BoneLabelComponent(product, qrCode),
            LabelType.Flag => new FlagLabelComponent(product, qrCode),
            _ => throw new ArgumentOutOfRangeException(nameof(labelType)),
        };

    // ─── Documents ────────────────────────────────────────────────────────

    /// <summary>
    /// One thermal-printer page per product; page size equals the physical label dimensions.
    /// </summary>
    private sealed class ThermalLabelDocument(LabelType labelType, Product[] products, IReadOnlyList<byte[]> qrCodes)
        : IDocument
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
                    page.Size(new PageSize(widthMM, LabelHeightFor(labelType), Unit.Millimetre));
                    page.Margin(0);
                    page.DefaultTextStyle(BaseStyle);

                    page.Content().Component(CreateLabelComponent(labelType, product, qrCode));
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
        IReadOnlyList<byte[]> qrCodes
    ) : IDocument
    {
        public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

        public DocumentSettings GetSettings() => DocumentSettings.Default;

        public void Compose(IDocumentContainer container)
        {
            float labelWidthMM = LabelWidthFor(labelType);
            float labelHeightMM = LabelHeightFor(labelType);
            PageSize pageSize = ResolvePageSize(sheetSize);

            float usableWidthMM = pageSize.Width / PointsPerMM - 2f * SheetMarginMM;
            float usableHeightMM = pageSize.Height / PointsPerMM - 2f * SheetMarginMM;

            int cols = GridCount(usableWidthMM, labelWidthMM);
            int rows = GridCount(usableHeightMM, labelHeightMM);

            foreach (var pageItems in products.Zip(qrCodes).Chunk(cols * rows))
            {
                container.Page(page =>
                {
                    page.Size(pageSize);
                    page.Margin(SheetMarginMM, Unit.Millimetre);
                    page.DefaultTextStyle(BaseStyle);
                    page.Content().Column(col => RenderGrid(col, pageItems, labelWidthMM, labelHeightMM, cols, rows));
                });
            }
        }

        private void RenderGrid(
            ColumnDescriptor col,
            (Product product, byte[] qrCode)[] items,
            float labelWidthMM,
            float labelHeightMM,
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

                col.Item().Row(rowDesc => RenderRow(rowDesc, items, rowStart, cols, labelWidthMM, labelHeightMM));
            }
        }

        private void RenderRow(
            RowDescriptor rowDesc,
            (Product product, byte[] qrCode)[] items,
            int rowStart,
            int cols,
            float labelWidthMM,
            float labelHeightMM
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
                        .Height(labelHeightMM, Unit.Millimetre)
                        .Border(SheetBorderWidthMM, Unit.Millimetre)
                        .BorderColor(Colors.Grey.Darken1)
                        .Component(CreateLabelComponent(labelType, product, qrCode));
                }
                else
                {
                    // Empty placeholder — preserves grid alignment.
                    rowDesc.ConstantItem(labelWidthMM, Unit.Millimetre).Height(labelHeightMM, Unit.Millimetre);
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
    /// Bone label: [Face₁ (ProductFace 30mm) | Neck blank (10mm) | Face₂ weight+code (30mm)]<br/>
    /// Weight is omitted for <see cref="PricingMode.FixedCost"/> products.
    /// </summary>
    private sealed class BoneLabelComponent(Product product, byte[] qrCode) : IComponent
    {
        public void Compose(IContainer container)
        {
            container.Row(row =>
            {
                // Face₁ — shared product face with QR code.
                row.ConstantItem(BoneFaceWidthMM, Unit.Millimetre)
                    .Component(new ProductFaceComponent(product, qrCode));

                // Neck — intentionally blank; the fold zone that wraps the jewelry wire.
                row.ConstantItem(BoneNeckWidthMM, Unit.Millimetre);

                // Face₂ — large gross weight for quick identification at a glance (weight-based);
                // FixedCost products have no weight, so only the product code is shown.
                // Content is right-aligned so it sits at the outer edge of the label.
                row.ConstantItem(BoneFaceWidthMM, Unit.Millimetre)
                    .Padding(1f, Unit.Millimetre)
                    .Column(col =>
                    {
                        if (product.GrossWeight is decimal boneWeight)
                            col.Item()
                                .AlignRight()
                                .Text(FormatWeight(boneWeight))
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
    /// Flag label: [Face₁ QR+StoreName(rotated 90°) 27mm | Face₂ StoreName+Code+Purity+Weight 27mm | Neck blank 40mm]<br/>
    /// Height: 14 mm. Purity and weight are omitted for <see cref="PricingMode.FixedCost"/> products.
    /// </summary>
    private sealed class FlagLabelComponent(Product product, byte[] qrCode) : IComponent
    {
        public void Compose(IContainer container)
        {
            container.Row(row =>
            {
                // Face₁ — QR code on the left; store name rotated 90° counterclockwise on the right.
                row.ConstantItem(FlagFace1WidthMM, Unit.Millimetre)
                    .Padding(1f, Unit.Millimetre)
                    .Row(face1 =>
                    {
                        face1.ConstantItem(QRCodeSizeMM, Unit.Millimetre).AlignMiddle().Image(qrCode);

                        face1.ConstantItem(1f, Unit.Millimetre); // gap

                        // RotateLeft(): text runs bottom-to-top, fitting the full label height.
                        face1
                            .RelativeItem()
                            .RotateLeft()
                            .AlignCenter()
                            .AlignMiddle()
                            .Text(Truncate(product.Store?.Name ?? string.Empty, MaxLabelCodeLength))
                            .Style(BaseStyle.FontSize(DetailsFontSize));
                    });

                // Face₂ — store name (top) | code | purity + gross weight (bottom).
                row.ConstantItem(FlagFace2WidthMM, Unit.Millimetre)
                    .Padding(1f, Unit.Millimetre)
                    .Column(col =>
                    {
                        col.Item()
                            .Text(Truncate(product.Store?.Name ?? string.Empty, MaxLabelCodeLength))
                            .Style(BaseStyle.FontSize(DetailsFontSize));

                        col.Item()
                            .Text(Truncate(product.Code, MaxLabelCodeLength))
                            .Style(BaseStyle.FontSize(ProductCodeFontSize).Bold());

                        if (product is { Purity: not Karat.None, GrossWeight: decimal flagWeight })
                            col.Item()
                                .Text($"{FormatPurityForLabel(product.Purity)}  {FormatWeight(flagWeight)}")
                                .Style(BaseStyle.FontSize(DetailsFontSize));
                    });

                // Neck — intentionally blank; the fold zone that wraps the jewelry wire.
                row.ConstantItem(FlagNeckWidthMM, Unit.Millimetre);
            });
        }
    }

    /// <summary>
    /// Shared outward face used by both <see cref="BoneLabelComponent"/> (Face₁)
    /// and <see cref="FlagLabelComponent"/> (Face₁):
    /// QR code (8 mm) | product code | karat (weight-based) | gross weight (weight-based) | store name.
    /// <see cref="PricingMode.FixedCost"/> products skip karat and weight rows entirely.
    /// </summary>
    private sealed class ProductFaceComponent(Product product, byte[] qrCode) : IComponent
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

                            if (product is { Purity: not Karat.None, GrossWeight: decimal faceWeight })
                            {
                                col.Item()
                                    .Text(FormatPurityForLabel(product.Purity))
                                    .Style(BaseStyle.FontSize(DetailsFontSize));

                                col.Item().Text(FormatWeight(faceWeight)).Style(BaseStyle.FontSize(DetailsFontSize));
                            }

                            if (!string.IsNullOrWhiteSpace(product.Store?.Name))
                            {
                                col.Item()
                                    .Text(Truncate(product.Store.Name, MaxLabelCodeLength))
                                    .Style(BaseStyle.FontSize(DetailsFontSize));
                            }
                        });
                });
        }
    }
}
