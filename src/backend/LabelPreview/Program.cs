using KuyumSmart.Application.Common;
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

Product[] products =
[
    new()
    {
        Code = "YZK-001",
        Purity = Karat.Karat14,
        WeightInGrams = 3.50m,
        Cost = 0.585m,
        ProfitMargin = 15m,
    },
    new()
    {
        Code = "KLY-002",
        Purity = Karat.Karat18,
        WeightInGrams = 7.20m,
        Cost = 0.750m,
        ProfitMargin = 20m,
    },
    new()
    {
        Code = "BLZ-003",
        Purity = Karat.Karat22,
        WeightInGrams = 15.80m,
        Cost = 0.916m,
        ProfitMargin = 12m,
    },
    new()
    {
        Code = "KLP-004",
        Purity = Karat.Karat8,
        WeightInGrams = 2.10m,
        Cost = 0.333m,
        ProfitMargin = 25m,
    },
    new()
    {
        Code = "KPE-005",
        Purity = Karat.Karat24,
        WeightInGrams = 5.55m,
        Cost = 0.999m,
        ProfitMargin = 10m,
    },
];

byte[][] qrCodes = Enumerable.Repeat(fakePng, products.Length).ToArray();

// ─────────────────────────────────────────────────────────────────────────────
// ÖNIZLEME MODU — aşağıdaki satırlardan istediğini yorumdan çıkar,
// kaydet → dotnet watch otomatik yeniler → Companion güncellenir.
// ─────────────────────────────────────────────────────────────────────────────
var document = LabelDocumentFactory.Create(LabelType.Bone, products, qrCodes, includePrice: false);

//  LabelDocumentFactory.Create(LabelType.Bone, products, qrCodes, includePrice: true);
//  LabelDocumentFactory.Create(LabelType.Flag, products, qrCodes, includePrice: false);
//  LabelDocumentFactory.Create(LabelType.Flag, products, qrCodes, includePrice: true);
//  LabelDocumentFactory.CreateSheet(LabelType.Bone, LabelSheetSize.A4,     products, qrCodes, includePrice: false);
//  LabelDocumentFactory.CreateSheet(LabelType.Bone, LabelSheetSize.A5,     products, qrCodes, includePrice: false);
//  LabelDocumentFactory.CreateSheet(LabelType.Bone, LabelSheetSize.Letter, products, qrCodes, includePrice: false);
//  LabelDocumentFactory.CreateSheet(LabelType.Flag, LabelSheetSize.A4,     products, qrCodes, includePrice: false);
//  LabelDocumentFactory.CreateSheet(LabelType.Flag, LabelSheetSize.A4,     products, qrCodes, includePrice: true);

await document.ShowInCompanionAsync();
