# Plan — Zebra ZD621R RFID Label Printing in Product List

## Context

Mevcut "Etiket Yazdır" modalı aslında yalnızca PDF üretiyor (QuestPDF → `byte[]`), ancak butonu "PDF Oluştur", başlığı "Etiket Yazdır" — kavramsal tutarsızlık var ve gerçek yazıcıya gönderme yok.

Hedef:

1. Tutarsızlığı gider: başlık "Etiket Yazdır" kalsın, butonlar ve alt-metinler seçilen `LabelType`'a göre ayrışsın (PDF modu vs Zebra yazıcı modu).
2. ZD621R RFID yazıcıya **Zebra Browser Print** üzerinden ZPL gönder (RFID `^RFW` encoding dahil).
3. SaaS olduğu için ZPL şablonu **tenant-bazlı** sakla (`TenantSettings.LabelZplTemplate`). UI editörü bu iterasyonda yok — yalnızca şema + varsayılan şablon + backend render.
4. Şablon değişkenlerini (`{PRODUCT_CODE}`, `{WEIGHT}`, `{EPC}` vb.) **backend** renderlasın. Frontend sadece nihai ZPL string'ini `127.0.0.1`'deki Browser Print servisine yollar.
5. EPC değeri Product.Id'den deterministik türetilsin — yeni kolon/migration yok.

---

## Backend

### 1. `TenantSettings` — yeni kolon

- File: [backend/Domain/Tenants/TenantSettings.cs](backend/Domain/Tenants/TenantSettings.cs)
- Add: `public string? LabelZplTemplate { get; set; }` (nullable, boş ise gömülü varsayılan kullanılır).
- File: [backend/Infrastructure/Data/Configurations/TenantSettingsConfiguration.cs](backend/Infrastructure/Data/Configurations/TenantSettingsConfiguration.cs) — kolon `HasColumnType("nvarchar(max)")`.
- Migration: `dotnet ef migrations add AddTenantLabelZplTemplate --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations` (repo root'tan).

### 2. Varsayılan ZPL şablonu — gömülü sabit ✅

- File: `backend/Infrastructure/Services/Label/DefaultZplTemplate.cs`
- Uyarlanan iki-bloklu yapı: **ConfigBlock** (batch başında bir kez — yazıcı ayarları, `^PR5,5`) + **LabelBlock** (her ürün için tekrar).
- Boyutlar: `^PW200 ^LL224` (80 mm bant genişliği).
- RFID bloğu: `^RFW,H,,3,3` (EPC Bank, hex encoding, slot 3).
- Şablon değişkenleri (gerçek uygulama — plan'daki `{TITLE}` / `{TITLE_VERTICAL}` kaldırıldı):
  `{PRODUCT_CODE}`, `{KARAT}`, `{WEIGHT}`, `{BRAND}`, `{QR_DATA}`, `{EPC}`, `{PRINT_COUNT}`.
  - `{BRAND}` = **tenant adı** (mağaza markası), kategorisi değil.
  - Tüm display değerleri (`{PRODUCT_CODE}`, `{KARAT}`, `{WEIGHT}`, `{BRAND}`) **büyük harf**; yalnızca `{QR_DATA}` (URL) büyük harfe dönüştürülmez.
- Konfigürasyon bloğu (`^XA ~TA000…^XZ`) yalnızca batch'in **başında bir kez** yazılır; label bloğu her ürün için tekrarlanır.

### 3. EPC üretici — deterministik 96-bit (24 hex) ✅

- File: `backend/Infrastructure/Services/Label/EpcGenerator.cs`
- **Gerçek format** (plan'daki basit concat güncellendi):
  `EPC = "4B535" || tenantId (4 hex, X4) || storeId (3 hex, X3) || "0000" || productId (8 hex, X8)`
  - Önek `4B535` = ASCII "KS" + S (KuyumSmart tanımlayıcısı).
  - StoreId ürün entity'sinden okunur — plan'da yoktu.
  - Toplam 24 hex karakter (96-bit, EPC Gen2 GID-96 uyumlu).
- **Sınır doğrulama** (`ArgumentOutOfRangeException.ThrowIf*`):
  - `tenantId`: 1–65535 (`0xFFFF`); `storeId`: 1–4095 (`0xFFF`); `productId` ≥ 1.
- Deterministik: aynı (tenantId, storeId, productId) → aynı EPC (retag güvenli).
- Cross-tenant çakışması yok: tenant ID her EPC'de kodlanıyor.

### 4. ZPL label renderer ✅

- File: `backend/Infrastructure/Services/Label/ZplLabelRenderer.cs`
- Interface: `IZplLabelRenderer` (`Application/Common/Interfaces/Services/`) — DI'a kayıtlı, `IOptions<PublicAccessOptions>` inject.
- İmza: `string Render(Product[] products, string? tenantTemplate, int printCount)`.
- `tenantTemplate` null/boş ise `DefaultZplTemplate.Content` kullanılır.
- Basit `{KEY}` replace, `StringComparison.OrdinalIgnoreCase`.
- ZPL düz metin — `^`/`~` escape gerekmez (değerler DB kaynaklı, kontrol karakteri içermez).
- **Karat formatlama**: Yeni `Karat.ToLabelString()` extension metodu — altın karat → `"14K"`, gümüş → `"925"`, None veya GramBased → `""`.
- **Ağırlık**: `GrossWeight.ToString("F2", CultureInfo.InvariantCulture) + " GR"` (büyük harf).
- **BRAND**: `product.Tenant.Name.ToUpperInvariant()` — tenant adı.

### 5. MediatR command + endpoint — ZPL üretimi ✅

- Folder: `backend/Application/Products/GenerateProductLabelsZpl/`
  - `GenerateProductLabelsZplCommand.cs` — record:
    ```csharp
    public sealed record GenerateProductLabelsZplCommand(int[] ProductIds, int PrintCount = 1)
        : ICommand<string>, ITenantScoped;
    ```
  - Handler mantığı (gerçek uygulama):
    1. `ICurrentUser.TenantId` ile explicit tenantId filtresi (defense-in-depth; EF global filtresi de aktif).
    2. `dbContext.Products.AsNoTracking().Include(p => p.Tenant).Where(p => p.TenantId == tenantId && request.ProductIds.Contains(p.Id))` — Tenant navigasyon dahil (BRAND için).
    3. Eksik ID kontrolü: `ProductIds` içinde DB'de bulunmayan varsa `ProductErrors.NotFound(missingId)`.
    4. Sıralama: request'teki `ProductIds` sırasına göre yeniden sırala.
    5. `dbContext.TenantSettings` → `LabelZplTemplate ?? null` — renderer null ile çağrılırsa default kullanılır.
    6. `zplRenderer.Render(products, tenantTemplate, request.PrintCount)` → ZPL string.
    7. ⛔ **ShortCode null kontrolü kaldırıldı** — `ShortCode` artık non-nullable; aşağıdaki nota bakın.
  - Değişken haritası (renderda kullanılan):
    | Değişken | Kaynak |
    |---|---|
    | `{PRODUCT_CODE}` | `p.Code.ToUpperInvariant()` |
    | `{KARAT}` | `p.Purity.ToLabelString()` |
    | `{WEIGHT}` | `p.GrossWeight.ToString("F2") + " GR"` |
    | `{BRAND}` | `p.Tenant.Name.ToUpperInvariant()` |
    | `{QR_DATA}` | `{PublicBaseUrl}/p/{p.ShortCode}` (URL, büyük harfe dönüştürülmez) |
    | `{EPC}` | `EpcGenerator.Generate(tenantId, p.StoreId, p.Id)` |
    | `{PRINT_COUNT}` | `request.PrintCount.ToString()` |
  - Validator: `GenerateProductLabelsZplCommandValidator.cs` — `ProductIds.NotEmpty()`, `PrintCount ∈ [1, 50]`.
- File: [backend/Api/Endpoints/Products.cs](backend/Api/Endpoints/Products.cs) — `group.MapPost(GenerateZplLabels, "labels/zpl")` policy: `SecurityExtensions.TenantAdminPolicy`. Handler: `Results.Ok(zpl)` (JSON string body → NSwag `Observable<string>`).

### 5a. ShortCode — non-nullable (bu oturumda eklendi) ✅

- **Domain**: `Product.ShortCode` `string?` → `string ShortCode { get; set; } = string.Empty`.
  - İki aşamalı insert: ürün oluşturulurken `ShortCode = ""` ile INSERT, aynı transaction içinde `ShortCode = Encode(tenantId, id)` ile UPDATE. Committed row'lar asla boş değildir.
- **EF konfigürasyonu**: `HasMaxLength(50).IsRequired()` + index filtresi `[ShortCode] <> '' AND [IsDeleted] = 0` — boş string placeholder unique kısıtlamadan muaf.
- **Migration**: `MakeProductShortCodeRequired` — explicit `UPDATE [Products] SET [ShortCode] = '' WHERE [ShortCode] IS NULL` ekli (AlterColumn öncesi güvenlik ağı); `defaultValue: ""` kaldırıldı (kalıcı SQL DEFAULT kısıtlaması kurulmasını önlemek için).
- **DTO**: `ProductBaseDto.ShortCode` `string?` → `string = string.Empty`.
- **Kaldırılanlar**: `ProductErrors.ShortCodeMissing`, `"Product.Label.ShortCodeMissing"` çevirileri (tr/en/de).
- **NSwag notu**: `api-client.ts` henüz yeniden üretilmedi — `shortCode?: string | null` hâlâ var. Bir sonraki frontend deploy öncesi `dotnet run` + `npm run nswag` çalıştırılmalı.

---

## Frontend

### 7. Zebra Browser Print entegrasyonu

- Yeni bağımlılık: `zebra-browser-print-wrapper` (aktif, Promise-based TS wrapper; küçük, 1 bağımlılık). Alternatif olarak resmi `BrowserPrint-3.*.min.js` + `BrowserPrint-Zebra-1.*.min.js` script'lerini `angular/src/assets/zebra/` altına kopyalayıp `index.html`'de yüklemek. **Öneri: npm wrapper** — TypeScript tiplemesi, daha temiz DI.
- New service: [angular/src/app/core/services/zebra-print.service.ts](angular/src/app/core/services/zebra-print.service.ts)
  - Injectable, `providedIn: 'root'`.
  - State: `readonly status = signal<'idle' | 'ready' | 'unavailable' | 'error'>('idle')`, `readonly defaultPrinterName = signal<string | null>(null)`.
  - Methods:
    - `async detect(): Promise<void>` — `getDefaultPrinter()` + ready kontrolü; Browser Print yoksa `status='unavailable'`.
    - `async sendZpl(zpl: string): Promise<void>` — default device'a yollar; hatada toast + `status='error'`.
  - Browser Print servisi çalışmıyorsa verilen kullanıcı deneyimi: `ToastHelper.warn(...)` + indirilebilir setup linki (`https://www.zebra.com/us/en/support-downloads/printer-software/printer-setup-utilities.html`) içeren info mesajı.

### 8. `product-list.ts` + template

- File: [angular/src/app/features/products/product-list/product-list.ts](angular/src/app/features/products/product-list/product-list.ts)
- Değişken isim temizliği (kullanıcının istediği netlik):
  - `labelLoading` → `labelActionInProgress` (PDF **veya** RFID).
  - `generateLabels()` → `downloadPdf()` (sadece PDF path'i).
  - Yeni: `sendToZebra()` — `api.generateZplLabels({ productIds, printCount: 1 })` → `zebraPrintService.sendZpl(zpl)`.
  - Dinamik action button: `readonly isRfidMode = computed(() => selectedLabelType() === 'Rfid')`.
- File: [angular/src/app/features/products/product-list/product-list.html](angular/src/app/features/products/product-list/product-list.html) (satır 645-739 arasındaki dialog):
  - Sheet size select'ini `@if (!isRfidMode())` ile sar.
  - Alt bilgi satırı: RFID modunda `labels.printerStatusReady` / `labels.printerStatusUnavailable` göster (zebra service signal'inden).
  - Footer action butonu: `isRfidMode()` ise `label = t('labels.sendToPrinter')`, `icon = 'pi pi-print'`, `(onClick) = sendToZebra()`; değilse `label = t('labels.downloadPdf')`, `icon = 'pi pi-download'`, `(onClick) = downloadPdf()`.
- NSwag regenerate: `dotnet run` (Terminal 1) + `npm run nswag` (Terminal 2) — `ProductsClient.generateZplLabels()` üretilir.

### 9. i18n — 3 dil (tr-TR / en-US / de-DE)

- File'lar: [angular/public/assets/i18n/tr-TR.json](angular/public/assets/i18n/tr-TR.json), `en-US.json`, `de-DE.json`.
- Mevcut `labels.generate` değerini (`"PDF Oluştur"` vb.) güncelle → key'i yeniden adlandır:
  - `labels.generate` → `labels.downloadPdf` ("PDF İndir" / "Download PDF" / "PDF herunterladen").
- Yeni key'ler:
  - `labels.sendToPrinter` ("Yazıcıya Gönder" / "Send to Printer" / "An Drucker senden")
  - `labels.printerStatusReady` ("Yazıcı hazır: {{name}}" / ...)
  - `labels.printerStatusUnavailable` ("Zebra Browser Print yüklü değil. Yüklemek için tıklayın." / ...)
  - `labels.printerSendSuccess` ("{{count}} etiket yazıcıya gönderildi." / ...)
  - `labels.printerSendError` ("Yazıcıya gönderim başarısız." / ...)
- Backend `AppTranslations.*.json`'a dokunmaya gerek yok (error kodları yeni değil; handler sadece mevcut `Product.NotFound` vb. kullanıyor).

---

## Kritik dosyalar (özet)

**Backend — Tamamlananlar ✅**

- [backend/Domain/Tenants/TenantSettings.cs](backend/Domain/Tenants/TenantSettings.cs) — `LabelZplTemplate` property eklendi
- [backend/Infrastructure/Data/Configurations/TenantSettingsConfiguration.cs](backend/Infrastructure/Data/Configurations/TenantSettingsConfiguration.cs) — `nvarchar(max)` konfigürasyonu
- `backend/Infrastructure/Data/Migrations/*_AddTenantLabelZplTemplate.cs` ✅
- `backend/Infrastructure/Data/Migrations/*_MakeProductShortCodeRequired.cs` ✅ (bu oturumda eklendi)
- `backend/Infrastructure/Services/Label/DefaultZplTemplate.cs` ✅
- `backend/Infrastructure/Services/Label/EpcGenerator.cs` ✅ — format: `4B535{tenantId:X4}{storeId:X3}0000{productId:X8}`
- `backend/Infrastructure/Services/Label/ZplLabelRenderer.cs` ✅ — `IZplLabelRenderer`
- `backend/Application/Products/GenerateProductLabelsZpl/*.cs` ✅ (3 dosya)
- [backend/Api/Endpoints/Products.cs](backend/Api/Endpoints/Products.cs) — `POST /api/products/labels/zpl` eklendi ✅
- [backend/Domain/Products/Product.cs](backend/Domain/Products/Product.cs) — `ShortCode` non-nullable ✅
- [backend/Infrastructure/Data/Configurations/ProductConfiguration.cs](backend/Infrastructure/Data/Configurations/ProductConfiguration.cs) — ShortCode `.IsRequired()`, yeni index filtresi ✅
- [backend/Application/Products/Common/ProductBaseDto.cs](backend/Application/Products/Common/ProductBaseDto.cs) — `ShortCode` non-nullable ✅

**Frontend — Henüz yapılmadı**

- `angular/src/app/core/services/zebra-print.service.ts` (yeni)
- [angular/src/app/features/products/product-list/product-list.ts](angular/src/app/features/products/product-list/product-list.ts)
- [angular/src/app/features/products/product-list/product-list.html](angular/src/app/features/products/product-list/product-list.html)
- 3 × i18n JSON
- `angular/package.json` — `zebra-browser-print-wrapper` ekle
- **NSwag yenileme**: `dotnet run` (Terminal 1) + `npm run nswag` (Terminal 2) — `shortCode` non-nullable olacak

---

## Test & Doğrulama (end-to-end)

1. **Migration:**

   ```
   dotnet ef database update --project backend/Infrastructure --startup-project backend/Api
   ```

   SSMS: `TenantSettings.LabelZplTemplate` kolonu ve `Products.ShortCode NOT NULL` doğrula.

2. **EPC determinism**: Aynı `(tenantId, storeId, productId)` → her çağrıda aynı 24-hex EPC. Sınır test: `tenantId=65536` → `ArgumentOutOfRangeException`.

3. **API**: `dotnet run` → `POST /api/products/labels/zpl` (TenantAdmin cookie):

   ```json
   { "productIds": [1, 2], "printCount": 1 }
   ```

   Kontroller:
   - `^XA` ile başlıyor, `^XZ` ile bitiyor.
   - Her ürün için ayrı label bloğu tekrarlanıyor; ConfigBlock yalnızca başta bir kez.
   - `{...}` placeholder kalmamış (render tam).
   - `^RFW,H,,3,3^FD<24-hex>^FS` — her ürün için farklı ve deterministik EPC.
   - `{BRAND}` = tenant adı (büyük harf); kategori adı değil.
   - `{KARAT}` = `"14K"` / `"925"` / `""` (GramBased için).
   - QR URL: `https://{domain}/p/{shortCode}` — shortCode asla boş değil.

4. **Frontend** (henüz yapılmadı):
   - `npm run nswag` → `ProductsClient.generateZplLabels` üretildi; `shortCode: string` (non-nullable).
   - PDF akışı regresyon yok; RFID akışında sheet size gizli.
   - Browser Print yokken graceful hata.

5. **Fiziksel yazıcı testi (ZD621R)**:
   - RFID etiket rulosu takılı; `^RFW` komutunun anlamsız (non-RFID) etiket üzerine basılmaması için uyarı.
   - Aynı ürün tekrar basıldığında EPC aynı (determinism).

6. **Regresyon**: SuperAdmin modal açabiliyor; TenantStaff "Etiket Yazdır" butonu göremez.

---

## Kapsam dışı (bilinçli)

- Tenant'a özel ZPL şablonunu UI'dan düzenleme → ayrı bir iterasyon; şema hazır.
- `UpdateTenantLabelDefaultsCommand`'a template alanı ekleme → UI yoksa YAGNI, atla.
- ZD621R'dan status readback (`~HS`, `sendThenRead`) — KISS; ilk sürümde hata toast yeterli.
- Etiket önizleme (ZPL → resim) — gelecek iterasyon.
