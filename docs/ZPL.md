# Referans — Zebra ZD621R RFID Etiket Yazdırma

**Durum: Tümü tamamlandı ✅**

## Genel Mimari

- Backend ZPL'i render edip `text/plain` döner.
- Frontend ZPL string'ini doğrudan `http://127.0.0.1:9100` adresindeki **Zebra Browser Print Agent** servisine gönderir (npm paketi yok, doğrudan `fetch`). Browser Print Agent, eski Browser Print'in yerini alan modern sürümdür; USB ve ağ yazıcılarını destekler.
- ZPL şablonu tenant-bazlı saklanır (`TenantSettings.LabelZplTemplate`). Boşsa embedded default kullanılır.
- EPC deterministik türetilir; yeni kolon gerekmez.

## Backend Dosyaları

| Dosya                                                                       | Durum | Not                                                                           |
| --------------------------------------------------------------------------- | ----- | ----------------------------------------------------------------------------- |
| `src/backend/Domain/Tenants/TenantSettings.cs`                                  | ✅    | `LabelZplTemplate` nullable property                                          |
| `src/backend/Infrastructure/Data/Configurations/TenantSettingsConfiguration.cs` | ✅    | `nvarchar(max)`                                                               |
| `src/backend/Infrastructure/Data/Migrations/*_AddTenantLabelZplTemplate.cs`     | ✅    |                                                                               |
| `src/backend/Infrastructure/Services/Label/DefaultZplTemplate.cs`               | ✅    | ConfigBlock + LabelBlock, `^PW599 ^LL288`, ZD621R 203dpi 75×36mm              |
| `src/backend/Infrastructure/Services/Label/EpcGenerator.cs`                     | ✅    | `4B535{tenantId:D5}0{productId:D10}` (21 char, 80-bit)                        |
| `src/backend/Infrastructure/Services/Label/ZplLabelRenderer.cs`                 | ✅    | `IOptions<LabelOptions>` inject; `ZplTemplateRenderer` ile `{KEY}` replace    |
| `src/backend/Infrastructure/Services/Label/ZplTemplateRenderer.cs`              | ✅    | Static yardımcı; `^` ve `~` karakterleri sanitize edilir                      |
| `src/backend/Application/Common/Interfaces/Services/IZplLabelRenderer.cs`       | ✅    |                                                                               |
| `src/backend/Application/Products/GenerateProductLabelsZpl/*.cs`                | ✅    | Command + Handler + Validator (3 dosya)                                       |
| `src/backend/Api/Endpoints/Products.cs`                                         | ✅    | `POST /api/products/labels/zpl` — `TenantAdminPolicy`                         |
| `src/backend/Domain/Products/Product.cs`                                        | ✅    | `ShortCode` nullable (`string?`)                                              |
| `src/backend/Infrastructure/Data/Configurations/ProductConfiguration.cs`        | ✅    | nullable, filtreli unique index `[ShortCode] IS NOT NULL AND [IsDeleted] = 0` |
| `src/backend/Application/Products/Common/ProductBaseDto.cs`                     | ✅    | `ShortCode string?` nullable                                                  |

## Frontend Dosyaları

| Dosya                                                              | Durum | Not                                                                     |
| ------------------------------------------------------------------ | ----- | ----------------------------------------------------------------------- |
| `src/angular/src/app/core/services/zebra-print.service.ts`             | ✅    | Doğrudan `fetch` → `127.0.0.1:9100`; npm paketi yok                     |
| `src/angular/src/app/features/products/product-list/product-list.ts`   | ✅    | `isRfidMode`, `labelActionInProgress`, `downloadPdf()`, `sendToZebra()` |
| `src/angular/src/app/features/products/product-list/product-list.html` | ✅    | Sheet size `@if (!isRfidMode())`, dinamik footer butonu                 |
| `src/angular/public/assets/i18n/tr-TR.json`                            | ✅    | `labels.sendToPrinter`, `printerStatus*`, `printerSend*`                |
| `src/angular/public/assets/i18n/en-US.json`                            | ✅    |                                                                         |
| `src/angular/public/assets/i18n/de-DE.json`                            | ✅    |                                                                         |
| `src/angular/src/app/core/api/` (üretilen istemci)                     | ✅    | İstemci yenilendi, `generateZplLabels()` mevcut                         |

## Temel Notlar

**EPC formatı:** `4B535{tenantId:D5}0000{productId:D10}` — toplam 24 karakter. Tüm değişken segmentler decimal (0–9) olduğundan cihaz tarafında doğrudan `int.Parse` ile okunabilir; hex dönüşümü gerekmez. Decimal rakamlar geçerli hex karakterler olduğundan `^RFW,H` komutu chip'e doğru binary'i yazar. Sınırlar: `tenantId` 1–99999, `productId` 1–int.MaxValue.

**Parse-back** (cihaz veya SP): `int.Parse(epc[14..24])` → productId, `int.Parse(epc[5..10])` → tenantId.

**ZPL şablon yapısı:** İki blok — ConfigBlock bir kez (batch başında), LabelBlock her ürün için tekrar. Tek bloklu tenant şablonları da desteklenir (tüm blok tekrar eder).

**Değişken haritası:**
| `{PRODUCT_CODE}` | `p.Code.ToUpperInvariant()` |
| `{KARAT}` | `p.Purity.ToLabelString()` — `"14K"` / `"925"` / `""` (FixedCost için boş) |
| `{WEIGHT}` | `p.GrossWeight.ToString("0.00") + " GR"` (sadece GramBased; FixedCost için boş) |
| `{BRAND}` | `p.Tenant.Name.ToUpperInvariant()` |
| `{QR_DATA}` | `{PublicBaseUrl}/p/{p.ShortCode}` (büyük harfe dönüştürülmez) |
| `{EPC}` | `EpcGenerator.Generate(tenantId, p.Id)` |
| `{PRINT_COUNT}` | `request.PrintCount.ToString()` |

**ShortCode:** Nullable (`string?`). Arka plan servis tarafından `Encode(tenantId, id)` ile INSERT sonrasında set edilir (insert anında `null` olabilir). Filtreli unique index: `[ShortCode] IS NOT NULL AND [IsDeleted] = 0` — null değerler index kapsamı dışındadır.

**ZebraPrintService durumları:** `idle → checking → ready / unavailable / error`. `detect()` modal açılışında çağrılır. Browser Print çalışmıyorsa `unavailable` + toast.

## Kapsam Dışı

- Tenant ZPL şablonu UI editörü (şema hazır, UI yok)
- Yazıcıdan status readback (`~HS`)
- Etiket önizleme (ZPL → görsel)
