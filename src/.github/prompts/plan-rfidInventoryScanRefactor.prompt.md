# Plan: RFID Envanter Sayım Refactor (KISS)

Sayım akışını uçtan uca sadeleştir. **Tek snapshot tablosu = tek doğruluk kaynağı** (Found/Missing/Surplus). 5 ayrı subquery → 2 aggregate. Confusing isimler temizlendi. StoreId/StoreName snapshot'a eklendi. Hedef: ürün sorgularında sıfır JOIN.

---

## Anahtar Kararlar

1. **Snapshot'a `Kind` enum'u**: `Stock` (sayım açılışı, aktif ürünler) | `Surplus` (sayım kapanışı, taranan ama snapshot'ta olmayan ürünler). **Tüm Found/Missing/Surplus sorguları tek tablodan** — Products'a JOIN yok, `WithDeleted()` yok, `categoryName→Category.Name` order-by hack'i yok.
2. **Yeniden adlandırma** (clarity > backwards compat):
   - `ScannedCount` → `TagsScanned` (toplam okunan tag = matched + unmatched)
   - `UnknownCount` → `UnknownTags`
   - Identity: `TagsScanned == FoundCount + SurplusCount + UnknownTags`
3. **MatchPercentage = DTO computed get-only** (DB'de yok, handler'larda hesap yok).
4. **TenantId, snapshot ve detail tablolarına eklenir** → `ITenantEntity`, otomatik query filter, defense-in-depth.
5. **`State` (snapshot) ve `ReadCount` (detail) silinir** — kullanılmıyor / SP zaten Active filtresi yapıyor.
6. **`InventoryStockProductSnapshot`'a StoreId + StoreName + State eklenir**. Semantik per-Kind:
   - **Kind=Stock**: snapshot açılışındaki taramaya tabi mağaza ve sabit `Active` state (SP zaten filtreli)
   - **Kind=Surplus**: ürünün sayım kapanışındaki **gerçek (live) StoreId/StoreName ve State**'i — Surplus tab'ında "farklı mağaza" / "Sold/Reserved durumda" ürünleri görmek + filtrelemek için
7. **Dead code**: `InventoryScanReportDto` ve `InventoryStock.Tenant` nav silinir.
8. **SP signature ve result-set shape AYNI kalır** (RFID cihaz contract sabit) — sadece body refactor.
9. **EF index'leri**: `(TenantId, StoreId, Created DESC)` + `(TenantId, Created DESC)` + snapshot'ta `(InventoryStockId, Kind)`.

---

## Faz 1 — Domain & Infrastructure

Bağımlılık: yok. Bu fazın tamamı paralel yazılır, son adım migration.

### 1.1 Domain — yeni/güncellenmiş entity'ler

- `Domain/InventoryStocks/SnapshotKind.cs` **(YENİ)**:
  ```csharp
  public enum SnapshotKind { Stock = 1, Surplus = 2 }
  ```
- `Domain/InventoryStocks/InventoryStock.cs`:
  - Rename: `ScannedCount` → `TagsScanned`, `UnknownCount` → `UnknownTags`
  - Sil: `Tenant` navigation property (kullanılmıyor)
- `Domain/InventoryStocks/InventoryStockDetail.cs`:
  - Ekle: `int TenantId` + `ITenantEntity` marker
  - Sil: `ReadCount` (YAGNI — hiçbir yerde gösterilmiyor)
- `Domain/InventoryStocks/InventoryStockProductSnapshot.cs`:
  - Ekle: `int TenantId`, `int StoreId`, `string StoreName`, `SnapshotKind Kind`
  - **Koru** `ProductState State` — Kind=Stock için her zaman Active, Kind=Surplus için ürünün live state'i (Sold/Reserved/Active fark eder)
  - Marker: `ITenantEntity`

### 1.2 EF Configurations

- `InventoryStockConfiguration.cs`:
  - 6 count kolonuna `HasDefaultValue(0)` — kısa blok
  - Index: `(TenantId, StoreId, Created)` + `(TenantId, Created)` (standalone TenantId zaten otomatik)
  - `Tenant` nav kaldırıldığından `HasOne(Tenant)` sil
- `InventoryStockDetailConfiguration.cs`:
  - EPC: `varchar(200)`, column name `EPC`, required
  - `ReadCount` konfigürasyonu sil
  - Product nav: `IsRequired(false)` + `Restrict` (scan history korunur)
  - Unique: `(InventoryStockId, EPC)` | Non-unique: `(InventoryStockId, ProductId)`
- `InventoryStockProductSnapshotConfiguration.cs`:
  - PK: `(InventoryStockId, ProductId)`
  - Mevcut string boyutları + decimal precision koru
  - Ekle: `StoreName` `HasMaxLength(200)` Required, `Kind` enum (int)
  - State korunur (var olan kolon, semantik genişletildi)
  - Ekle index: `(InventoryStockId, Kind)` — Found/Missing/Surplus split için

### 1.3 IApplicationDbContext

DbSet'ler değişmez (`InventoryStocks`, `InventoryStockDetails`, `InventoryStockProductSnapshots`).

### 1.4 Migration

```powershell
# repo root'dan çalıştır
dotnet ef migrations add RefactorInventoryScanFlow `
  --project backend/Infrastructure `
  --startup-project backend/Api `
  --output-dir Data/Migrations
```

Migration'da:

- **Sil**: `ScannedCount`, `UnknownCount` (InventoryStocks), `State` (Snapshots), `ReadCount` (Details)
- **Ekle**: `TagsScanned`, `UnknownTags` (InventoryStocks); `TenantId`, `StoreId`, `StoreName`, `Kind` (Snapshots); `TenantId` (Details)
- Production değil → data-migration script yazılmaz, veri kaybı kabul

### 1.5 SP Refactor (`RFID_SPs.sql`)

**Signature ve result-set shape AYNI kalır** (cihaz contract sabit).

**`RFID_GetProductSnapshot` body:**

1. StoreName'i değişkene al, NULL ise THROW (mevcut mantık, sadeleştirildi)
2. InventoryStock INSERT (TenantId, StoreId, StoreName, Notes, Created, CreatedBy)
3. Snapshot INSERT — `TenantId`, `StoreId`, `StoreName`, `Kind=1` ekle; `State` yazmaz (sadece `State=1` filtreli ürünler snapshot'a girer)
4. `StockAtCount = @@ROWCOUNT` (ayrı `UPDATE+COUNT` subquery'si yok)
5. Result set 1: `Id` | Result set 2: `ProductId, Code, NetWeight, IsInStock=1`

**`RFID_InsInventoryStock` body:**

1. Tenant + StoreId + StoreName — tek SELECT ile UPDLOCK
2. Detail INSERT (idempotent NOT EXISTS, EPC validation aynı). `TenantId` yazılır, `ReadCount` yazılmaz
3. **YENİ adım**: Surplus snapshot satırlarını Kind=2 ile yaz — `Products+Categories+Stores`'tan denormalize. Surplus rows için `StoreId/StoreName = Products.StoreId / Stores.Name` (live), `State = Products.State` (live). Snapshot'ta zaten Kind=1 olmayan ve detail'de resolve olmuş ürünler için
4. Stats hesaplama: 5 scalar subquery → 2 aggregate:
   - Detail'den: `TagsScanned` (non-null ProductId count), `UnknownTags` (null ProductId count)
   - Snapshot'tan: `FoundCount` (Kind=1 ∩ scanned), `MissingCount` (Kind=1 NOT scanned), `SurplusCount` (Kind=2 count)
5. Tek UPDATE ile InventoryStocks'a yazar

---

## Faz 2 — Application Layer

Bağımlılık: Faz 1 tamamlanmış olmalı.

### 2.1 DTO'lar

- `Application/InventoryStocks/Common/InventoryScanReportDto.cs` — **SİL** (kullanılmıyor)
- `Application/InventoryStocks/Common/InventoryStockSummaryDto.cs`:
  - Rename: `ScannedCount` → `TagsScanned`, `UnknownCount` → `UnknownTags`
  - `MatchPercentage` artık `init` değil, **computed get-only**:
    ```csharp
    public decimal MatchPercentage => StockAtCount > 0
        ? Math.Min(100m, Math.Round((decimal)FoundCount / StockAtCount * 100, 1))
        : 0m;
    ```
- `Application/InventoryStocks/Common/InventoryProductDto.cs`:
  - **Ekle**: `int StoreId`, `string StoreName`, `ProductState State` — Surplus tab'ında ürünün anlık mağazası ve durumu için (Found/Missing'de bilgisel; UI sadece Surplus'ta gösterip filter sunar)
- `Application/InventoryStocks/Common/InventoryStockMappingConfig.cs` — değişmez (ProductId→Id map)

### 2.2 Handler'lar

**`GetInventoryStocksQueryHandler`** — anonymous projection + manuel mapping kaldır:

```csharp
return await dbContext.InventoryStocks
    .WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)
    .WhereIf(request.DateOn, s => s.Created >= dateStart!.Value && s.Created < dateEnd!.Value)
    .OrderBy(request.OrderBy ?? "Created desc")
    .ProjectToPagedAsync<InventoryStockSummaryDto>(request);
```

**`GetInventoryScanReportQueryHandler`** — sadeleşir:

```csharp
var dto = await dbContext.InventoryStocks.AsNoTracking()
    .Where(s => s.Id == request.Id)
    .ProjectToType<InventoryStockSummaryDto>()
    .FirstOrDefaultAsync(cancellationToken);

return dto is null
    ? Result.Failure<InventoryStockSummaryDto>(InventoryStockErrors.NotFound(request.Id))
    : dto;
```

**`GetInventoryScanProductsQueryHandler`** — tek tablo, private metotlar SİLİNİR:

```csharp
var query = dbContext.InventoryStockProductSnapshots
    .AsNoTracking()
    .Where(s => s.InventoryStockId == request.InventoryStockId && s.Kind == expectedKind)
    // Found: Kind=Stock + scannedIds.Contains(s.ProductId)
    // Missing: Kind=Stock + !scannedIds.Contains(s.ProductId)
    // Surplus: Kind=Surplus (no scannedIds join needed)
    .WhereIf(request.CategoryName, s => s.CategoryName.Contains(request.CategoryName!))
    .WhereIf(request.MetalType, s => s.MetalType == request.MetalType!.Value)
    .WhereIf(request.StoreId, s => s.StoreId == request.StoreId!.Value)        // Surplus filter
    .WhereIf(request.State, s => s.State == request.State!.Value)              // Surplus filter
    .WhereIf(request.SearchTerm, s => s.Code.Contains(request.SearchTerm!))
    .OrderBy(request.OrderBy ?? "Code")
    .ProjectToType<InventoryProductDto>();
```

`GetInventoryScanProductsQuery` record'una eklenir: `int? StoreId`, `ProductState? State`. Validator'da `StoreId > 0` ve `State IsInEnum` (opsiyonel).

`EnrichWithImageUrlsAsync` aynı kalır (image key live Products'tan).

### 2.3 Localization (backend)

`InventoryStock.Get.NotFound` error key değişmez. Yeni key gerekmez.

---

## Faz 3 — Frontend (Angular)

Bağımlılık: Faz 2 tamamlandı + NSwag regenerate.

### 3.1 NSwag Regenerate

```powershell
# Terminal 1
cd backend/Api; dotnet run

# Terminal 2 (ayrı terminal)
cd angular; npm run nswag
```

### 3.2 Component Güncellemeleri

**`inventory-scan-list.ts`:**

- `resolveRowStyles`: `scan.scannedCount` → `scan.tagsScanned` (isPerfect kontrolü)
  - Semantik: `isPerfect = stockAtCount > 0 && stockAtCount === foundCount` (tagsScanned'a gerek yok — foundCount yeterli)

**`inventory-scan-report.ts`:**

- Summary cards: `r.scannedCount` → `r.tagsScanned`
- YENİ kart: UnknownTags (`inventory.report.unknownTags`, icon `pi-question-circle`, iconColor `slate`)
- **Surplus tab eklemeleri**:
  - Tabloya iki yeni kolon: **Mağaza** (`storeName`) ve **Durum** (`state` — Active/Sold/Reserved badge'i ile)
  - Tablo header'ında store dropdown filter (LookupDataService.stores) + state dropdown filter (ProductState enum) — sadece Surplus tab aktifken görünür
  - Filter değerleri `TableState` üzerinden backend `StoreId` + `State` query param'larına bağlanır
  - Found/Missing tab'ında bu kolonlar gizli (her satır aynı store, hep Active — gürültü)

### 3.3 i18n — 3 Dil (TR/EN/DE)

Güncellenecek dosyalar:

- `angular/public/assets/i18n/tr-TR.json`
- `angular/public/assets/i18n/en-US.json`
- `angular/public/assets/i18n/de-DE.json`

Yeni key'ler:

| Key                              | TR              | EN              | DE                |
| -------------------------------- | --------------- | --------------- | ----------------- |
| `inventory.col.tagsScanned`      | Okunan Tag      | Tags Scanned    | Gescannte Tags    |
| `inventory.report.tagsScanned`   | Okunan Tag      | Tags Scanned    | Gescannte Tags    |
| `inventory.report.unknownTags`   | Bilinmeyen Tag  | Unknown Tags    | Unbekannte Tags   |
| `inventory.col.currentStore`     | Mevcut Mağaza   | Current Store   | Aktueller Laden   |
| `inventory.col.currentState`     | Mevcut Durum    | Current State   | Aktueller Status  |
| `inventory.filter.storePh`       | Mağaza filtrele | Filter store    | Laden filtern     |
| `inventory.filter.statePh`       | Durum filtrele  | Filter state    | Status filtern    |

---

## Faz 4 — Dokümantasyon

Bağımlılık: Faz 1-3 tamamlandı (gerçeği yansıtmak için).

`docs/RFID-INVENTORY-SCAN.md`:

- Yeni `SnapshotKind` enum'unu "Source of Truth" tablosuna ekle
- Yeni snapshot kolonları (`TenantId`, `StoreId`, `StoreName`, `Kind`) belgele
- Found/Missing/Surplus tek tablodan çözüldüğünü vurgula
- SP body değişikliklerini özetle

---

## Doğrulama

1. `dotnet build backend/KuyumSmart.slnx -nologo` → 0 error
2. `dotnet ef database update --project backend/Infrastructure --startup-project backend/Api` → schema beklenen
3. SSMS smoke:
   - `EXEC RFID_GetProductSnapshot @TenantId=1, @StoreId=1, @UserId=1` → 2 result set
   - `EXEC RFID_InsInventoryStock @id=<id>, @tagsJson='[{"Epc":"4B5350000100100000000001","Count":3}]'` → counts doğru
4. Swagger: GET `/api/inventory-stocks`, `/api/inventory-stocks/{id}`, `/api/inventory-stocks/{id}/products?ProductType=Found|Missing|Surplus`
5. FE smoke: list + report açılıyor, filter ve tab geçişleri çalışıyor
6. Tenant isolation: foreign tenant ID ile `GET /api/inventory-stocks/{id}` → 404

---

## Dosya Listesi

| Dosya                                                                                           | İşlem                                           |
| ----------------------------------------------------------------------------------------------- | ----------------------------------------------- |
| `backend/Domain/InventoryStocks/SnapshotKind.cs`                                                | YENİ                                            |
| `backend/Domain/InventoryStocks/InventoryStock.cs`                                              | Rename TagsScanned/UnknownTags, Tenant nav sil  |
| `backend/Domain/InventoryStocks/InventoryStockDetail.cs`                                        | TenantId ekle, ReadCount sil                    |
| `backend/Domain/InventoryStocks/InventoryStockProductSnapshot.cs`                               | TenantId/StoreId/StoreName/Kind ekle, State sil |
| `backend/Infrastructure/Data/Configurations/InventoryStockConfiguration.cs`                     | Tenant HasOne sil, index/default refactor       |
| `backend/Infrastructure/Data/Configurations/InventoryStockDetailConfiguration.cs`               | ReadCount kaldır                                |
| `backend/Infrastructure/Data/Configurations/InventoryStockProductSnapshotConfiguration.cs`      | Yeni kolonlar + (InventoryStockId, Kind) index  |
| `backend/Infrastructure/Data/Migrations/*_RefactorInventoryScanFlow.cs`                         | YENİ (generated)                                |
| `backend/Infrastructure/Data/Scripts/RFID_SPs.sql`                                              | SP body refactor (signature aynı)               |
| `backend/Application/InventoryStocks/Common/InventoryScanReportDto.cs`                          | SİL                                             |
| `backend/Application/InventoryStocks/Common/InventoryStockSummaryDto.cs`                        | Rename + computed MatchPercentage               |
| `backend/Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQuery.cs`             | ProjectToPagedAsync sadeleştirme                |
| `backend/Application/InventoryStocks/GetInventoryScanReport/GetInventoryScanReportQuery.cs`     | ProjectToType sadeleştirme                      |
| `backend/Application/InventoryStocks/GetInventoryScanProducts/GetInventoryScanProductsQuery.cs` | Tek tablo, private metotlar sil                 |
| `angular/src/app/core/api/api-client.ts`                                                        | NSwag regenerate (manuel düzenlenMEZ)           |
| `angular/.../inventory-scan-list/inventory-scan-list.ts`                                        | resolveRowStyles güncelle                       |
| `angular/.../inventory-scan-report/inventory-scan-report.ts`                                    | tagsScanned + UnknownTags kartı                 |
| `angular/.../inventory-scan-report/inventory-scan-report.html`                                  | UnknownTags kartı ekle                          |
| `angular/public/assets/i18n/tr-TR.json`                                                         | Yeni key'ler                                    |
| `angular/public/assets/i18n/en-US.json`                                                         | Yeni key'ler                                    |
| `angular/public/assets/i18n/de-DE.json`                                                         | Yeni key'ler                                    |
| `docs/RFID-INVENTORY-SCAN.md`                                                                   | Güncelle                                        |

---

## Scope Sınırları

**Dahil**: 3 entity refactor, 3 EF config, 2 SP body refactor, 1 migration, 3 handler sadeleştirme, 1 DTO sil + 1 DTO computed property, NSwag regenerate, FE rename + UnknownTags kartı + i18n, doc update.

**Hariç**: Caching (real-time veri), endpoint auth değişikliği, SP signature/result-set shape değişikliği, Product/ProductImage refactor, prod data-migration script'i.
