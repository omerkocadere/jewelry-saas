# Referans — Zebra ZD621R RFID Etiket Yazdırma

**Durum: Tümü tamamlandı ✅**

## Genel Mimari

- Backend ZPL'i render edip `text/plain` döner.
- Frontend ZPL string'ini doğrudan `http://127.0.0.1:9100` adresindeki **Zebra Browser Print Agent** servisine gönderir (npm paketi yok, doğrudan `fetch`). Browser Print Agent, eski Browser Print'in yerini alan modern sürümdür; USB ve ağ yazıcılarını destekler.
- ZPL şablonu tenant-bazlı saklanır (`TenantSettings.LabelZplTemplate`). Boşsa embedded default kullanılır.
- EPC deterministik türetilir; yeni kolon gerekmez.

## Backend Dosyaları

| Dosya                                                                       | Durum | Not                                                                        |
| --------------------------------------------------------------------------- | ----- | -------------------------------------------------------------------------- |
| `backend/Domain/Tenants/TenantSettings.cs`                                  | ✅    | `LabelZplTemplate` nullable property                                       |
| `backend/Infrastructure/Data/Configurations/TenantSettingsConfiguration.cs` | ✅    | `nvarchar(max)`                                                            |
| `backend/Infrastructure/Data/Migrations/*_AddTenantLabelZplTemplate.cs`     | ✅    |                                                                            |
| `backend/Infrastructure/Data/Migrations/*_MakeProductShortCodeRequired.cs`  | ✅    |                                                                            |
| `backend/Infrastructure/Services/Label/DefaultZplTemplate.cs`               | ✅    | ConfigBlock + LabelBlock, `^PW599 ^LL288`, ZD621R 203dpi 75×36mm           |
| `backend/Infrastructure/Services/Label/EpcGenerator.cs`                     | ✅    | `4B535{tenantId:X4}{storeId:X3}0000{productId:X8}` (24 hex, 96-bit)        |
| `backend/Infrastructure/Services/Label/ZplLabelRenderer.cs`                 | ✅    | `IOptions<LabelOptions>` inject; `ZplTemplateRenderer` ile `{KEY}` replace |
| `backend/Infrastructure/Services/Label/ZplTemplateRenderer.cs`              | ✅    | Static yardımcı; `^` ve `~` karakterleri sanitize edilir                   |
| `backend/Application/Common/Interfaces/Services/IZplLabelRenderer.cs`       | ✅    |                                                                            |
| `backend/Application/Products/GenerateProductLabelsZpl/*.cs`                | ✅    | Command + Handler + Validator (3 dosya)                                    |
| `backend/Api/Endpoints/Products.cs`                                         | ✅    | `POST /api/products/labels/zpl` — `TenantAdminPolicy`                      |
| `backend/Domain/Products/Product.cs`                                        | ✅    | `ShortCode` non-nullable (`string = string.Empty`)                         |
| `backend/Infrastructure/Data/Configurations/ProductConfiguration.cs`        | ✅    | `.IsRequired()`, filtreli unique index                                     |
| `backend/Application/Products/Common/ProductBaseDto.cs`                     | ✅    | `ShortCode string` non-nullable                                            |

## Frontend Dosyaları

| Dosya                                                              | Durum | Not                                                                     |
| ------------------------------------------------------------------ | ----- | ----------------------------------------------------------------------- |
| `angular/src/app/core/services/zebra-print.service.ts`             | ✅    | Doğrudan `fetch` → `127.0.0.1:9100`; npm paketi yok                     |
| `angular/src/app/features/products/product-list/product-list.ts`   | ✅    | `isRfidMode`, `labelActionInProgress`, `downloadPdf()`, `sendToZebra()` |
| `angular/src/app/features/products/product-list/product-list.html` | ✅    | Sheet size `@if (!isRfidMode())`, dinamik footer butonu                 |
| `angular/public/assets/i18n/tr-TR.json`                            | ✅    | `labels.sendToPrinter`, `printerStatus*`, `printerSend*`                |
| `angular/public/assets/i18n/en-US.json`                            | ✅    |                                                                         |
| `angular/public/assets/i18n/de-DE.json`                            | ✅    |                                                                         |
| `angular/src/app/core/api/api-client.ts`                           | ✅    | NSwag yenilendi, `generateZplLabels()` mevcut                           |

## Temel Notlar

**EPC formatı:** `4B535{tenantId:X4}{storeId:X3}0000{productId:X8}` — toplam 24 hex karakter. Sınırlar: `tenantId` 1–65535, `storeId` 1–4095, `productId` ≥ 1.

**ZPL şablon yapısı:** İki blok — ConfigBlock bir kez (batch başında), LabelBlock her ürün için tekrar. Tek bloklu tenant şablonları da desteklenir (tüm blok tekrar eder).

**Değişken haritası:**
| `{PRODUCT_CODE}` | `p.Code.ToUpperInvariant()` |
| `{KARAT}` | `p.Purity.ToLabelString()` — `"14K"` / `"925"` / `""` (FixedCost için boş) |
| `{WEIGHT}` | `p.GrossWeight.ToString("0.00") + " GR"` (sadece GramBased; FixedCost için boş) |
| `{BRAND}` | `p.Tenant.Name.ToUpperInvariant()` |
| `{QR_DATA}` | `{PublicBaseUrl}/p/{p.ShortCode}` (büyük harfe dönüştürülmez) |
| `{EPC}` | `EpcGenerator.Generate(tenantId, p.StoreId, p.Id)` |
| `{PRINT_COUNT}` | `request.PrintCount.ToString()` |

**ShortCode:** Non-nullable. İki aşamalı insert: önce `""` ile INSERT, aynı transaction'da `Encode(tenantId, id)` ile UPDATE. Filtreli unique index boş string'i muaf tutar.

**ZebraPrintService durumları:** `idle → checking → ready / unavailable / error`. `detect()` modal açılışında çağrılır. Browser Print çalışmıyorsa `unavailable` + toast.

## Kapsam Dışı

- Tenant ZPL şablonu UI editörü (şema hazır, UI yok)
- Yazıcıdan status readback (`~HS`)
- Etiket önizleme (ZPL → görsel)
