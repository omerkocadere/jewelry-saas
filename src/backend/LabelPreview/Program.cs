using KuyumSmart.Application.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Infrastructure.Services.Label;
using QuestPDF.Companion;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;

// Minimal 1×1 white PNG used as a QR code placeholder — keeps this tool free of DB/network deps
// Decoded once upfront to avoid repeated Base64 parsing.
byte[] fakePng = Convert.FromBase64String(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVQI12NgAAIABQ" + "AABjkB6QAAAABJRU5ErkJggg=="
);

// Each product has a Store for the store-name label rendering.
// Using object initializer with a stub Store (not a real DB object).
Product[] products =
[
    new()
    {
        Code = "YZK-001",
        Purity = Karat.Karat14,
        GrossWeight = 3.50m,
        NetWeight = 3.50m,
        Workmanship = 15.001m,
        ProfitMargin = 15m,
        Store = new() { Name = "Altın Pınar" },
    },
    new()
    {
        Code = "KLY-002",
        Purity = Karat.Karat18,
        GrossWeight = 7.20m,
        NetWeight = 7.00m,
        Workmanship = 20.500m,
        ProfitMargin = 20m,
        Store = new() { Name = "Altın Pınar" },
    },
    new()
    {
        Code = "BLZ-003",
        Purity = Karat.Karat22,
        GrossWeight = 15.80m,
        NetWeight = 15.80m,
        Workmanship = 12.000m,
        ProfitMargin = 12m,
        Store = new() { Name = "Güneş Kuyumculuk" },
    },
    new()
    {
        Code = "KLP-004",
        Purity = Karat.Karat8,
        GrossWeight = 2.10m,
        NetWeight = 2.10m,
        Workmanship = 8.250m,
        ProfitMargin = 25m,
        Store = new() { Name = "Güneş Kuyumculuk" },
    },
    new()
    {
        Code = "KPE-005",
        Purity = Karat.Karat24,
        GrossWeight = 5.55m,
        NetWeight = 5.30m,
        Workmanship = 5.000m,
        ProfitMargin = 10m,
        Store = new() { Name = "Altın Pınar" },
    },
    // FixedCost mode — purity and weight are not stored; labels must skip those fields.
    new()
    {
        Code = "FXD-006",
        PricingMode = PricingMode.FixedCost,
        FixedCostInfo = new FixedCostInfo(4500m, DisplayCurrency.TRY),
        ProfitMargin = 20m,
        Store = new() { Name = "Güneş Kuyumculuk" },
    },
];

byte[][] qrCodes = [.. Enumerable.Repeat(fakePng, products.Length)];

// ─────────────────────────────────────────────────────────────────────────────
// PREVIEW MODE — uncomment the desired line below,
// save → dotnet watch auto-reloads → Companion updates.
// ─────────────────────────────────────────────────────────────────────────────
var document = LabelDocumentFactory.Create(LabelType.Flag, products, qrCodes);

//  LabelDocumentFactory.Create(LabelType.Flag, products, qrCodes);
//  LabelDocumentFactory.CreateSheet(LabelType.Flag, LabelSheetSize.A4,     products, qrCodes);
//  LabelDocumentFactory.CreateSheet(LabelType.Flag, LabelSheetSize.A5,     products, qrCodes);
//  LabelDocumentFactory.CreateSheet(LabelType.Flag, LabelSheetSize.Letter, products, qrCodes);
//  LabelDocumentFactory.Create(LabelType.Rfid,     products, qrCodes);
//  LabelDocumentFactory.CreateSheet(LabelType.Rfid, LabelSheetSize.A4,     products, qrCodes);
//  LabelDocumentFactory.CreateSheet(LabelType.Rfid, LabelSheetSize.A5,     products, qrCodes);
//  LabelDocumentFactory.CreateSheet(LabelType.Rfid, LabelSheetSize.Letter, products, qrCodes);

await document.ShowInCompanionAsync();
