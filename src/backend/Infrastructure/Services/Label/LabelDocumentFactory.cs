using System.Globalization;
using KuyumSmart.Application.Common;
using KuyumSmart.Domain.Products;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Thin factory that produces typed <see cref="IDocument"/> instances for jewelry hang-tag labels.
/// Supports <strong>Flag</strong> (94 × 14 mm) and <strong>RFID</strong> (65 × 28 mm) formats,
/// either as individual thermal-printer pages (one per product) or as a grid on standard paper.
/// </summary>
/// <remarks>
/// <para><strong>Label anatomy:</strong></para>
/// <list type="bullet">
///   <item>Flag: [Face₁ (QR+StoreName) | Face₂ (StoreName+Code+optional purity/weight) | Neck] — neck wraps the jewelry wire.</item>
///   <item>RFID: [Upper (QR+StoreName) / Lower (Code+optional purity/weight) | Tail] — tail houses the RFID chip.</item>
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
    // ─── Label Dimensions ────────────────────────────────────────────────────────

    /// <summary>
    /// Flag (bookmark) label — total <strong>94 × 14 mm</strong>.
    /// <code>
    ///  ┌──────────────────────┬──────────────────────┬────────────────────────────────────────┐
    ///  │     Face₁ (27 mm)    │     Face₂ (27 mm)    │           Neck (40 mm)                 │
    ///  │  ┌──────┬──────────┐ │  ┌────────────────┐  │                                        │
    ///  │  │ QR   │StoreName │ │  │StoreName  (4pt)│  │   ← wraps around the jewelry wire      │
    ///  │  │ 11mm │rotated   │ │  │Code bold  (5pt)│  │                                        │
    ///  │  │      │  90°     │ │  │Karat   X.XXg   │  │                                        │
    ///  │  └──────┴──────────┘ │  └────────────────┘  │                                        │
    ///  └──────────────────────┴──────────────────────┴────────────────────────────────────────┘
    ///                                    14 mm tall
    /// </code>
    /// </summary>
    private static class Flag
    {
        public const float TotalWidthMM = 94f;
        public const float FaceWidthMM = 27f;

        /// <summary>Derived from TotalWidth − 2×Face; enforces the width invariant (= 40mm).</summary>
        public const float NeckWidthMM = TotalWidthMM - 2f * FaceWidthMM;
        public const float HeightMM = 14f;

        /// <summary>1mm padding → 12mm usable height; 11mm QR leaves 1mm slack.</summary>
        public const float QrCodeSizeMM = 11f;
    }

    /// <summary>
    /// RFID label — total <strong>65 × 28 mm</strong>.
    /// <code>
    ///  ┌─────────────────────────────┬────────────────────────────────────────────────┐
    ///  │       Face (25 mm)          │               Tail (40 mm)                     │
    ///  │  ┌───────────────────────┐  │                                                │
    ///  │  │  Upper zone (25×14 mm)│  │                                                │
    ///  │  │  ┌──────┬──────────┐  │  │   ← houses RFID chip (no-print zone)           │
    ///  │  │  │ QR   │StoreName │  │  │                                                │
    ///  │  │  │ 11mm │rotated90°│  │  │                                                │
    ///  │  │  └──────┴──────────┘  │  │                                                │
    ///  │  ├───────────────────────┤  │                                                │
    ///  │  │  Lower zone (25×14 mm)│  │                                                │
    ///  │  │  Code bold   (5pt)    │  │                                                │
    ///  │  │  Karat X.XXg (4pt)    │  │                                                │
    ///  │  └───────────────────────┘  │                                                │
    ///  └─────────────────────────────┴────────────────────────────────────────────────┘
    ///                                    28 mm tall
    /// </code>
    /// </summary>
    private static class Rfid
    {
        public const float FaceWidthMM = 25f;
        public const float ZoneHeightMM = 14f; // height of each stacked zone
        public const float TailWidthMM = 40f;
        public const float TotalWidthMM = FaceWidthMM + TailWidthMM; // = 65mm
        public const float TotalHeightMM = 2f * ZoneHeightMM; // = 28mm

        /// <summary>1mm padding → 12mm usable; 11mm QR leaves 1mm slack.</summary>
        public const float QrCodeSizeMM = 11f;
    }

    // ─── Typography ──────────────────────────────────────────────────────────────

    private static class Typography
    {
        public const int ProductCodeFontSize = 5;
        public const int DetailsFontSize = 4;
        public const int MaxCodeLength = 20;
    }

    // ─── Sheet Layout ────────────────────────────────────────────────────────────

    private static class Sheet
    {
        public const float MarginMM = 5f;
        public const float GapMM = 3f;
        public const float BorderWidthMM = 0.3f;
    }

    // ─── Rendering Primitives ────────────────────────────────────────────────────

    private static readonly CultureInfo LabelCulture = CultureInfo.GetCultureInfo("tr-TR");

    // QuestPDF stores PageSize.Width/Height in points (1 pt = 1/72 inch).
    // Dividing by this constant converts points → millimetres for grid math.
    private const float PointsPerMM = 72f / 25.4f;

    // Applied via page.DefaultTextStyle() — all text inside a page inherits it.
    private static readonly TextStyle BaseStyle = TextStyle
        .Default.FontFamily("Arial")
        .FontSize(Typography.DetailsFontSize);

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

    private static (float widthMM, float heightMM) LabelSizeFor(LabelType labelType) =>
        labelType switch
        {
            LabelType.Flag => (Flag.TotalWidthMM, Flag.HeightMM),
            LabelType.Rfid => (Rfid.TotalWidthMM, Rfid.TotalHeightMM),
            _ => throw new ArgumentOutOfRangeException(nameof(labelType), labelType, null),
        };

    private static IComponent CreateLabelComponent(LabelType labelType, Product product, byte[] qrCode) =>
        labelType switch
        {
            LabelType.Flag => new FlagLabelComponent(product, qrCode),
            LabelType.Rfid => new RfidLabelComponent(product, qrCode),
            _ => throw new ArgumentOutOfRangeException(nameof(labelType), labelType, null),
        };

    private static string FormatWeight(decimal weight) => weight.ToString("0.##", LabelCulture) + "g";

    private static string FormatPurity(Karat purity) => purity.GetDisplayString();

    private static string Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? string.Empty : value[..Math.Min(value.Length, maxLength)];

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
            var (widthMM, heightMM) = LabelSizeFor(labelType);

            foreach (var (product, qrCode) in products.Zip(qrCodes))
            {
                container.Page(page =>
                {
                    page.Size(new PageSize(widthMM, heightMM, Unit.Millimetre));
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
            var (labelWidthMM, labelHeightMM) = LabelSizeFor(labelType);
            PageSize pageSize = ResolvePageSize(sheetSize);

            float usableWidthMM = pageSize.Width / PointsPerMM - 2f * Sheet.MarginMM;
            float usableHeightMM = pageSize.Height / PointsPerMM - 2f * Sheet.MarginMM;

            int cols = GridCount(usableWidthMM, labelWidthMM);
            int rows = GridCount(usableHeightMM, labelHeightMM);

            foreach (var pageItems in products.Zip(qrCodes).Chunk(cols * rows))
            {
                container.Page(page =>
                {
                    page.Size(pageSize);
                    page.Margin(Sheet.MarginMM, Unit.Millimetre);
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
                    col.Item().Height(Sheet.GapMM, Unit.Millimetre);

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
                    rowDesc.ConstantItem(Sheet.GapMM, Unit.Millimetre);

                if (idx < items.Length)
                {
                    var (product, qrCode) = items[idx];
                    rowDesc
                        .ConstantItem(labelWidthMM, Unit.Millimetre)
                        .Height(labelHeightMM, Unit.Millimetre)
                        .Border(Sheet.BorderWidthMM, Unit.Millimetre)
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
                _ => throw new ArgumentOutOfRangeException(nameof(size), size, null),
            };

        private static int GridCount(float usableMM, float itemMM) =>
            Math.Max(1, (int)Math.Floor((usableMM + Sheet.GapMM) / (itemMM + Sheet.GapMM)));
    }

    // ─── Components ───────────────────────────────────────────────────────

    /// <summary>
    /// Renders a single Flag label at 94 × 14 mm.
    /// <list type="bullet">
    ///   <item><strong>Face₁</strong> — QR code (11 mm) + store name rotated 90° counterclockwise (fills height).</item>
    ///   <item><strong>Face₂</strong> — store name (top) / product code bold / karat + weight
    ///     (bottom; omitted for <see cref="PricingMode.FixedCost"/> products).</item>
    ///   <item><strong>Neck</strong> — 40 mm intentionally blank; the fold zone that wraps the jewelry wire.</item>
    /// </list>
    /// </summary>
    private sealed class FlagLabelComponent(Product product, byte[] qrCode) : IComponent
    {
        public void Compose(IContainer container)
        {
            container.Row(row =>
            {
                // Face₁ — QR code on the left; store name rotated 90° counterclockwise on the right.
                row.ConstantItem(Flag.FaceWidthMM, Unit.Millimetre)
                    .Padding(1f, Unit.Millimetre)
                    .Row(face1 =>
                    {
                        face1.ConstantItem(Flag.QrCodeSizeMM, Unit.Millimetre).AlignMiddle().Image(qrCode);

                        face1.ConstantItem(1f, Unit.Millimetre); // gap

                        // RotateLeft(): text runs bottom-to-top; AlignTop pushes it flush against the gap (QR side).
                        face1
                            .RelativeItem()
                            .RotateLeft()
                            .AlignCenter()
                            .AlignTop()
                            .Text(Truncate(product.Store?.Name, Typography.MaxCodeLength))
                            .Style(BaseStyle.FontSize(Typography.DetailsFontSize));
                    });

                // Face₂ — store name (top) | code | purity + gross weight (bottom).
                row.ConstantItem(Flag.FaceWidthMM, Unit.Millimetre)
                    .Padding(1f, Unit.Millimetre)
                    .AlignMiddle()
                    .Column(col =>
                    {
                        col.Item()
                            .Text(Truncate(product.Store?.Name, Typography.MaxCodeLength))
                            .Style(BaseStyle.FontSize(Typography.DetailsFontSize));

                        col.Item()
                            .Text(Truncate(product.Code, Typography.MaxCodeLength))
                            .Style(BaseStyle.FontSize(Typography.ProductCodeFontSize).Bold());

                        if (product is { Purity: not Karat.None, GrossWeight: decimal flagWeight })
                            col.Item()
                                .Text($"{FormatPurity(product.Purity)}  {FormatWeight(flagWeight)}")
                                .Style(BaseStyle.FontSize(Typography.DetailsFontSize));
                    });

                // Neck — intentionally blank; the fold zone that wraps the jewelry wire.
                row.ConstantItem(Flag.NeckWidthMM, Unit.Millimetre);
            });
        }
    }

    /// <summary>
    /// Renders a single RFID label at 65 × 28 mm.
    /// <list type="bullet">
    ///   <item><strong>Upper zone</strong> — QR code (11 mm) + store name rotated 90° counterclockwise (fills zone height).</item>
    ///   <item><strong>Lower zone</strong> — product code bold / karat + weight
    ///     (omitted for <see cref="PricingMode.FixedCost"/> products).</item>
    ///   <item><strong>Tail</strong> — 40 mm intentionally blank; the no-print zone that houses the RFID chip.</item>
    /// </list>
    /// </summary>
    private sealed class RfidLabelComponent(Product product, byte[] qrCode) : IComponent
    {
        public void Compose(IContainer container)
        {
            container.Row(row =>
            {
                // Face — two stacked zones, each Rfid.ZoneHeightMM tall.
                row.ConstantItem(Rfid.FaceWidthMM, Unit.Millimetre)
                    .Column(face =>
                    {
                        // Upper zone: QR code + store name rotated 90°.
                        face.Item()
                            .Height(Rfid.ZoneHeightMM, Unit.Millimetre)
                            .Padding(1f, Unit.Millimetre)
                            .Row(upper =>
                            {
                                upper.ConstantItem(Rfid.QrCodeSizeMM, Unit.Millimetre).AlignMiddle().Image(qrCode);

                                upper.ConstantItem(1f, Unit.Millimetre); // gap

                                upper
                                    .RelativeItem()
                                    .RotateLeft()
                                    .AlignCenter()
                                    .AlignTop()
                                    .Text(Truncate(product.Store?.Name, Typography.MaxCodeLength))
                                    .Style(BaseStyle.FontSize(Typography.DetailsFontSize));
                            });

                        // Lower zone: product code + purity + weight.
                        face.Item()
                            .Height(Rfid.ZoneHeightMM, Unit.Millimetre)
                            .Padding(1f, Unit.Millimetre)
                            .AlignMiddle()
                            .Column(lower =>
                            {
                                lower
                                    .Item()
                                    .Text(Truncate(product.Code, Typography.MaxCodeLength))
                                    .Style(BaseStyle.FontSize(Typography.ProductCodeFontSize).Bold());

                                if (product is { Purity: not Karat.None, GrossWeight: decimal rfidWeight })
                                    lower
                                        .Item()
                                        .Text($"{FormatPurity(product.Purity)}  {FormatWeight(rfidWeight)}")
                                        .Style(BaseStyle.FontSize(Typography.DetailsFontSize));
                            });
                    });

                // Tail — intentionally blank; houses the RFID chip (no-print zone).
                row.ConstantItem(Rfid.TailWidthMM, Unit.Millimetre);
            });
        }
    }
}
