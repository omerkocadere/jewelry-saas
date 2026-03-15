using System.Globalization;
using KuyumSmart.Application.Common;
using KuyumSmart.Domain.Products;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Builds QuestPDF <see cref="IDocument"/> objects for jewelry hang-tag labels.
/// Supports <strong>Bone</strong> (70 × 10 mm) and <strong>Flag</strong> (72 × 10 mm) formats,
/// either as individual thermal-printer pages (one per product) or as a grid on standard paper.
/// </summary>
/// <remarks>
/// <para><strong>Label anatomy:</strong></para>
/// <list type="bullet">
///   <item>Bone: [Face₁ 30mm | Neck 10mm | Face₂ 30mm]  — neck wraps the jewelry wire.</item>
///   <item>Flag: [ContentFace 42mm | Tail 30mm]          — tail wraps the jewelry wire.</item>
/// </list>
/// <para>Both types share the same <see cref="RenderProductFace"/> layout on the outward-facing side:
/// QR code (8 mm) followed by product code, karat purity and optional price in a vertical stack.
/// Face₂ / tail shows the weight large and the code small for quick identification.</para>
/// <para><strong>Sheet mode</strong> uses <see cref="GetSheetDimensionsMM"/> for both the page-size
/// declaration and the grid calculations, eliminating any intermediate unit conversion.</para>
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

    private static readonly CultureInfo LabelCulture = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly TextStyle DefaultStyle = TextStyle.Default.FontFamily("Arial").FontSize(DetailsFontSize);

    // ─── Public API ───────────────────────────────────────────────────────

    /// <summary>
    /// Creates an individual-label document: one thermal-printer page per product.
    /// </summary>
    public static IDocument Create(
        LabelType labelType,
        Product[] products,
        IReadOnlyList<byte[]> qrCodes,
        bool includePrice
    )
    {
        float labelWidthMM = LabelWidthFor(labelType);

        return Document.Create(container =>
        {
            for (int i = 0; i < products.Length; i++)
            {
                int idx = i; // capture for lambda
                container.Page(page =>
                {
                    page.Size(new PageSize(labelWidthMM, LabelHeightMM, Unit.Millimetre));
                    page.Margin(0.5f, Unit.Millimetre);
                    page.DefaultTextStyle(DefaultStyle);

                    page.Content().Element(c => RenderLabel(c, labelType, products[idx], qrCodes[idx], includePrice));
                });
            }
        });
    }

    /// <summary>
    /// Creates a sheet document: labels arranged in a grid on standard paper.
    /// Page size and grid geometry both derive from <see cref="GetSheetDimensionsMM"/>,
    /// so there is no separate unit-conversion step.
    /// </summary>
    public static IDocument CreateSheet(
        LabelType labelType,
        LabelSheetSize sheetSize,
        Product[] products,
        IReadOnlyList<byte[]> qrCodes,
        bool includePrice
    )
    {
        float labelWidthMM = LabelWidthFor(labelType);
        var (paperWidthMM, paperHeightMM) = GetSheetDimensionsMM(sheetSize);

        float usableWidthMM = paperWidthMM - 2f * SheetMarginMM;
        float usableHeightMM = paperHeightMM - 2f * SheetMarginMM;

        int cols = CalculateGridCount(usableWidthMM, labelWidthMM, SheetGapMM);
        int rows = CalculateGridCount(usableHeightMM, LabelHeightMM, SheetGapMM);
        int perPage = cols * rows;

        int totalPages = (int)Math.Ceiling((double)products.Length / perPage);

        return Document.Create(container =>
        {
            for (int pi = 0; pi < totalPages; pi++)
            {
                int pageStart = pi * perPage;
                int pageEnd = Math.Min(pageStart + perPage, products.Length);

                container.Page(page =>
                {
                    // Use mm values directly — same pattern as individual thermal pages.
                    page.Size(new PageSize(paperWidthMM, paperHeightMM, Unit.Millimetre));
                    page.Margin(SheetMarginMM, Unit.Millimetre);
                    page.DefaultTextStyle(DefaultStyle);

                    page.Content()
                        .Column(col =>
                        {
                            for (int r = 0; r < rows; r++)
                            {
                                int rowStart = pageStart + r * cols;
                                if (rowStart >= pageEnd)
                                    break;

                                if (r > 0)
                                    col.Item().Height(SheetGapMM, Unit.Millimetre);

                                col.Item()
                                    .Row(row =>
                                    {
                                        for (int c = 0; c < cols; c++)
                                        {
                                            int idx = rowStart + c;

                                            if (c > 0)
                                                row.ConstantItem(SheetGapMM, Unit.Millimetre);

                                            if (idx < pageEnd)
                                            {
                                                int localIdx = idx; // capture for lambda
                                                row.ConstantItem(labelWidthMM, Unit.Millimetre)
                                                    .Height(LabelHeightMM, Unit.Millimetre)
                                                    .Border(0.3f, Unit.Millimetre)
                                                    .BorderColor(Colors.Grey.Darken1)
                                                    .Element(c2 =>
                                                        RenderLabel(
                                                            c2,
                                                            labelType,
                                                            products[localIdx],
                                                            qrCodes[localIdx],
                                                            includePrice
                                                        )
                                                    );
                                            }
                                            else
                                            {
                                                // Empty placeholder — preserves grid alignment.
                                                row.ConstantItem(labelWidthMM, Unit.Millimetre)
                                                    .Height(LabelHeightMM, Unit.Millimetre);
                                            }
                                        }
                                    });
                            }
                        });
                });
            }
        });
    }

    // ─── Label renderers ──────────────────────────────────────────────────

    private static void RenderLabel(
        IContainer container,
        LabelType labelType,
        Product product,
        byte[] qrCode,
        bool includePrice
    )
    {
        if (labelType == LabelType.Bone)
            RenderBoneLabel(container, product, qrCode, includePrice);
        else
            RenderFlagLabel(container, product, qrCode, includePrice);
    }

    /// <summary>
    /// Bone: [Face₁ (ProductFace 30mm) | Neck blank (10mm) | Face₂ weight+code (30mm)]
    /// </summary>
    private static void RenderBoneLabel(IContainer container, Product product, byte[] qrCode, bool includePrice)
    {
        container.Row(row =>
        {
            // Face₁ — shared product face with QR code.
            row.ConstantItem(BoneFaceWidthMM, Unit.Millimetre)
                .Element(c => RenderProductFace(c, product, qrCode, includePrice));

            // Neck — the fold/wrap zone; intentionally blank.
            row.ConstantItem(BoneNeckWidthMM, Unit.Millimetre);

            // Face₂ — large weight for quick identification at a glance.
            row.ConstantItem(BoneFaceWidthMM, Unit.Millimetre)
                .Padding(1f, Unit.Millimetre)
                .Column(col =>
                {
                    col.Item()
                        .Text(FormatWeight(product.WeightInGrams))
                        .Style(DefaultStyle.FontSize(WeightFontSize).Bold());

                    col.Item()
                        .Text(Truncate(product.Code, MaxLabelCodeLength))
                        .Style(DefaultStyle.FontSize(ProductCodeFontSize));
                });
        });
    }

    /// <summary>
    /// Flag: [ContentFace (ProductFace 42mm) | Tail rotated 90° (30mm)]
    /// The tail is rotated left so that text reads bottom-to-top when the
    /// label hangs on the jewelry wire.
    /// </summary>
    private static void RenderFlagLabel(IContainer container, Product product, byte[] qrCode, bool includePrice)
    {
        container.Row(row =>
        {
            // ContentFace — shared product face with QR code.
            row.ConstantItem(FlagContentWidthMM, Unit.Millimetre)
                .Element(c => RenderProductFace(c, product, qrCode, includePrice));

            // Tail — rotated so it wraps the wire and reads vertically.
            row.ConstantItem(FlagTailWidthMM, Unit.Millimetre)
                .RotateLeft()
                .AlignCenter()
                .AlignMiddle()
                .Padding(1f, Unit.Millimetre)
                .Column(col =>
                {
                    col.Item()
                        .Text(Truncate(product.Code, MaxLabelCodeLength))
                        .Style(DefaultStyle.FontSize(ProductCodeFontSize).Bold());

                    col.Item().Text(FormatWeight(product.WeightInGrams)).Style(DefaultStyle.FontSize(DetailsFontSize));
                });
        });
    }

    /// <summary>
    /// Shared product face: QR code (8 mm) + code + karat + optional price.
    /// Used on Bone Face₁ and Flag ContentFace.
    /// </summary>
    private static void RenderProductFace(IContainer container, Product product, byte[] qrCode, bool includePrice)
    {
        container
            .Padding(0.5f, Unit.Millimetre)
            .Row(row =>
            {
                // QR code.
                row.ConstantItem(QRCodeSizeMM, Unit.Millimetre).AlignMiddle().Image(qrCode);

                row.ConstantItem(1f, Unit.Millimetre); // gap

                // Text stack.
                row.RelativeItem()
                    .AlignMiddle()
                    .Column(col =>
                    {
                        col.Item()
                            .Text(Truncate(product.Code, MaxLabelCodeLength))
                            .Style(DefaultStyle.FontSize(ProductCodeFontSize).Bold());

                        col.Item().Text($"{(int)product.Purity}K").Style(DefaultStyle.FontSize(DetailsFontSize));

                        if (includePrice && product.Cost > 0)
                        {
                            // product.Cost is the gold fineness coefficient (0–1, e.g. 0.585 for 14K).
                            // Pure gold weight = Cost × total weight; shown as "Has" on the label.
                            var hasWeight = product.Cost * product.WeightInGrams;
                            col.Item()
                                .Text(hasWeight.ToString("0.###", LabelCulture) + "g")
                                .Style(DefaultStyle.FontSize(DetailsFontSize));
                        }
                    });
            });
    }

    // ─── Helpers ──────────────────────────────────────────────────────────

    /// <summary>
    /// Maximum number of labels that fit along one axis of the sheet,
    /// accounting for gap between labels.
    /// </summary>
    private static int CalculateGridCount(float usableMM, float itemMM, float gapMM) =>
        Math.Max(1, (int)Math.Floor((usableMM + gapMM) / (itemMM + gapMM)));

    /// <summary>
    /// Returns the physical paper dimensions in millimetres.
    /// Used for both the <see cref="PageSize"/> declaration and the grid-count calculation,
    /// so there is no need for a separate unit-conversion step.
    /// </summary>
    private static (float widthMM, float heightMM) GetSheetDimensionsMM(LabelSheetSize sheetSize) =>
        sheetSize switch
        {
            LabelSheetSize.A4 => (210f, 297f),
            LabelSheetSize.A5 => (148f, 210f),
            LabelSheetSize.Letter => (215.9f, 279.4f),
            _ => throw new ArgumentOutOfRangeException(nameof(sheetSize)),
        };

    private static float LabelWidthFor(LabelType labelType) =>
        labelType == LabelType.Bone ? BoneTotalWidthMM : FlagTotalWidthMM;

    private static string FormatWeight(decimal weight) => weight.ToString("0.##", LabelCulture) + "g";

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
