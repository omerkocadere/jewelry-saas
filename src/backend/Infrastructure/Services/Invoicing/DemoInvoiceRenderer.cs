using System.Globalization;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Pdf;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Infrastructure.Services.Invoicing;

/// <summary>A demo invoice drawn the way an e-Arşiv invoice reads — and stamped, on every page, as no invoice at all.</summary>
/// <remarks>
/// It shows the tenant exactly what its real invoice will carry — for gold and silver, the metal and the workmanship on
/// lines of their own under the special base, VAT only on the workmanship; for anything else, a line per piece — and
/// cannot pass for one: "DEMO – GEÇERSİZ" runs across every page, the number is DEMO-… (a preview's is none), and the
/// foot says so in words.
/// Turkish only: it stands in for a Turkish tax document.
/// </remarks>
internal sealed class DemoInvoiceRenderer : IDemoInvoiceRenderer
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private const string Watermark = "DEMO – GEÇERSİZ";

    public byte[] Render(DemoInvoice invoice)
    {
        QuestPdfRuntime.EnsureReady();

        return Document
            .Create(document =>
                document.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(1.5f, Unit.Centimetre);
                    page.DefaultTextStyle(TextStyle.Default.FontFamily(QuestPdfRuntime.Typeface).FontSize(9));

                    page.Header().Element(c => Header(c, invoice));
                    page.Content().PaddingVertical(12).Element(c => Content(c, invoice));
                    page.Footer().Element(Footer);

                    page.Foreground()
                        .AlignCenter()
                        .AlignMiddle()
                        .Rotate(-35)
                        .Text(Watermark)
                        .FontSize(64)
                        .Bold()
                        .FontColor("#40D32F2F");
                })
            )
            .GeneratePdf();
    }

    private static void Header(IContainer container, DemoInvoice invoice) =>
        container.Column(column =>
        {
            column
                .Item()
                .Background(Colors.Red.Lighten4)
                .Padding(6)
                .AlignCenter()
                .Text("DEMO FATURA — MALİ DEĞERİ YOKTUR, GİB'E İLETİLMEMİŞTİR")
                .Bold()
                .FontColor(Colors.Red.Darken3);

            column
                .Item()
                .PaddingTop(10)
                .Row(row =>
                {
                    row.RelativeItem().Element(c => Seller(c, invoice.Seller));

                    row.ConstantItem(200)
                        .Column(info =>
                        {
                            info.Item()
                                .Text(invoice.Kind == InvoiceKind.EInvoice ? "e-FATURA" : "e-ARŞİV FATURA")
                                .FontSize(16)
                                .Bold();
                            info.Item().PaddingTop(4).Element(c => Fact(c, "Fatura No", invoice.InvoiceNumber));
                            info.Item()
                                .Element(c =>
                                    Fact(
                                        c,
                                        "Fatura Tarihi",
                                        invoice.IssuedAt.AtTenant().ToString("dd.MM.yyyy HH:mm", Turkish)
                                    )
                                );
                            info.Item().Element(c => Fact(c, "Fatura Tipi", TypeName(invoice.Plan.Scheme)));
                            // What it was cut for, in the tenant's own words: an online order, or a fiş rung up at the counter.
                            var (number, date) =
                                invoice.Source == InvoiceSourceKind.ChannelOrder
                                    ? ("Sipariş No", "Sipariş Tarihi")
                                    : ("Fiş No", "Satış Tarihi");
                            info.Item().Element(c => Fact(c, number, invoice.NumberOnInvoice));
                            info.Item()
                                .Element(c => Fact(c, date, invoice.SoldAt.AtTenant().ToString("dd.MM.yyyy", Turkish)));
                        });
                });
        });

    /// <summary>The invoice type the demo prints, as PayFlex names it.</summary>
    private static string TypeName(TaxScheme scheme) =>
        scheme.InvoiceTypeOf() switch
        {
            InvoiceType.SpecialBase => "ÖZEL MATRAH",
            InvoiceType.Exemption => "İSTİSNA",
            _ => "SATIŞ",
        };

    private static void Seller(IContainer container, SellerIdentity seller) =>
        container.Column(column =>
        {
            column.Item().Text(seller.Title).Bold().FontSize(11);
            column.Item().Text(seller.AddressLine);
            column.Item().Text($"{seller.District} / {seller.City}");
            if (seller.Phone is { } phone)
                column.Item().Text($"Tel: {phone}");
            if (seller.Email is { } email)
                column.Item().Text($"E-posta: {email}");
            if (seller.HasWebAddress)
                column.Item().Text($"Web: {seller.WebAddress}");
            column.Item().Text($"Vergi Dairesi: {seller.TaxOffice}");
            column.Item().Text($"{InvoiceParty.SchemeOf(seller.TaxNumber)}: {seller.TaxNumber}");
        });

    private static void Content(IContainer container, DemoInvoice invoice) =>
        container.Column(column =>
        {
            column.Spacing(12);
            column.Item().Element(c => Buyer(c, invoice.Buyer));
            column.Item().Element(c => Lines(c, invoice));
            column.Item().AlignRight().Width(280).Element(c => Totals(c, invoice));
            // A standard counter sale has nothing to note: no code to give, nothing shipped. No empty box is drawn for it.
            if (invoice.Plan.Scheme.ReasonCode() is not null || invoice.Carrier.IsComplete)
                column.Item().Element(c => Notes(c, invoice));
        });

    private static void Buyer(IContainer container, InvoiceBuyer buyer) =>
        container
            .Border(0.5f)
            .BorderColor(Colors.Grey.Medium)
            .Padding(8)
            .Column(column =>
            {
                column.Item().Text("SAYIN").Bold();
                column.Item().Text(buyer.DisplayName);
                column.Item().Text(buyer.AddressLine);
                column.Item().Text($"{buyer.District} / {buyer.City} / {buyer.Country}");
                if (buyer.TaxOffice is { } office)
                    column.Item().Text($"Vergi Dairesi: {office}");
                column.Item().Text($"{InvoiceParty.SchemeOf(buyer.IdentityNumber)}: {buyer.IdentityNumber}");
            });

    /// <summary>
    /// The line table's columns: its heading, and how wide it is — a fixed width where a bold heading would
    /// otherwise break mid-word, a share of the rest where it would not.
    /// </summary>
    private static readonly (string Title, float? Width, float Share)[] LineColumns =
    [
        ("Sıra", 32, 0),
        ("Mal / Hizmet", null, 3),
        ("Miktar", 44, 0),
        ("Birim Fiyat", null, 1),
        ("KDV %", 46, 0),
        ("KDV", null, 1),
        ("Tutar", null, 1),
    ];

    /// <summary>
    /// The column a special-base invoice adds. A standard invoice has no special base, and no column to leave empty
    /// for one.
    /// </summary>
    private static readonly (string Title, float? Width, float Share) SpecialBaseColumn = ("Özel Matrah", null, 1);

    private static void Lines(IContainer container, DemoInvoice invoice) =>
        container.Table(table =>
        {
            var showsSpecialBase = invoice.Plan.Scheme.IsSpecialBase();
            var shown = showsSpecialBase ? [.. LineColumns, SpecialBaseColumn] : LineColumns;

            table.ColumnsDefinition(columns =>
            {
                foreach (var (_, width, share) in shown)
                {
                    if (width is { } points)
                        columns.ConstantColumn(points);
                    else
                        columns.RelativeColumn(share);
                }
            });

            table.Header(header =>
            {
                foreach (var (title, _, _) in shown)
                    header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(title).Bold();
            });

            var number = 0;
            foreach (var line in invoice.Plan.Lines)
            {
                number++;
                table.Cell().Element(Cell).Text(number.ToString(Turkish));
                table.Cell().Element(Cell).Text(line.Name);
                foreach (var figure in FiguresOf(line, showsSpecialBase))
                    table.Cell().Element(Cell).AlignRight().Text(figure);
            }

            static IContainer Cell(IContainer cell) =>
                cell.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(4).PaddingHorizontal(3);
        });

    /// <summary>A line's right-aligned cells, in the order of the columns after its name.</summary>
    private static IEnumerable<string> FiguresOf(InvoiceLine line, bool showsSpecialBase)
    {
        yield return "1 Adet";
        yield return Money(line.Amount);
        yield return Percent(line.VatPercent);
        yield return Money(line.Vat);
        yield return Money(line.Amount);

        // As PayFlex prints it: only the workmanship has a special base to show.
        if (showsSpecialBase)
            yield return line.Kind == InvoiceLineKind.Labor ? Money(line.TaxableAmount) : string.Empty;
    }

    private static void Totals(IContainer container, DemoInvoice invoice) =>
        container.Column(column =>
        {
            column
                .Item()
                .Element(c => Sum(c, "Mal / Hizmet Toplamı (KDV hariç)", invoice.Plan.TaxExclusive, bold: false));
            // One row per rate, as an invoice prints its VAT: every line at a rate adds to it.
            foreach (var rate in invoice.Plan.Lines.GroupBy(line => line.VatPercent))
                column
                    .Item()
                    .Element(c =>
                        Sum(c, $"Hesaplanan KDV ({Percent(rate.Key)})", rate.Sum(line => line.Vat), bold: false)
                    );
            column.Item().Element(c => Sum(c, "Vergiler Dahil Toplam", invoice.Plan.Total, bold: false));
            column.Item().Element(c => Sum(c, "Ödenecek Tutar", invoice.Plan.Total, bold: true));
        });

    private static void Notes(IContainer container, DemoInvoice invoice) =>
        container
            .Background(Colors.Grey.Lighten4)
            .Padding(8)
            .Column(column =>
            {
                if (invoice.Plan.Scheme.ReasonCode() is { } code)
                {
                    var label = invoice.Plan.Scheme.IsSpecialBase()
                        ? "Özel matrah nedeni"
                        : "Vergi istisna muafiyet sebebi";
                    column.Item().Text($"{label}: {code} — {invoice.Plan.Scheme.ReasonText()}");
                }
                // The pieces of a standard invoice are its lines; only a special-base one has them to name here.
                if (invoice.Plan.Scheme.IsSpecialBase() && InvoicedItem.Describe(invoice.Plan.Items) is { } products)
                    column.Item().Text($"Ürünler: {products}");
                // Nothing was shipped from the counter.
                if (invoice.Carrier.IsComplete)
                {
                    column
                        .Item()
                        .Text(
                            $"Gönderiyi taşıyan: {invoice.Carrier.Title} ({InvoiceParty.SchemeOf(invoice.Carrier.TaxNumber)}: {invoice.Carrier.TaxNumber})"
                        );
                }
                if (invoice.Plan is SpecialBasePlan special)
                {
                    column
                        .Item()
                        .Text(
                            $"İşçilik payı %{special.LaborSharePercent.ToString("0.##", Turkish)} (KDV dahil): {Money(special.LaborGross)}"
                        );
                }
            });

    private static void Footer(IContainer container) =>
        container.Row(row =>
        {
            row.RelativeItem()
                .Text("Bu belge KuyumSmart demo modunda üretilmiştir; fatura değildir ve hiçbir yere iletilmemiştir.")
                .FontSize(7)
                .FontColor(Colors.Grey.Darken1);
            row.ConstantItem(60)
                .AlignRight()
                .Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(7).FontColor(Colors.Grey.Darken1));
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
        });

    private static void Fact(IContainer container, string label, string value) =>
        container.Row(row =>
        {
            row.ConstantItem(80).Text($"{label}:").FontColor(Colors.Grey.Darken2);
            row.RelativeItem().Text(value).Bold();
        });

    private static void Sum(IContainer container, string label, decimal amount, bool bold) =>
        container
            .BorderBottom(0.5f)
            .BorderColor(Colors.Grey.Lighten1)
            .PaddingVertical(3)
            .Row(row =>
            {
                var text = row.RelativeItem().Text(label);
                var figure = row.ConstantItem(90).AlignRight().Text(Money(amount));
                if (bold)
                {
                    text.Bold();
                    figure.Bold();
                }
            });

    private static string Money(decimal amount) => $"{amount.ToString("N2", Turkish)} TL";

    private static string Percent(decimal rate) => $"%{rate.ToString("0.##", Turkish)}";
}
