# RFID Inventory Scan — Reference

**Branch:** `rfid-report` | **Stack:** .NET 10 / Angular 21

The RFID device connects directly to SQL Server via stored procedures. The web app is read-only via EF Core.

---

## Architecture

```
RFID Device ──(SQL)──▶ SQL Server ──(EF Core)──▶ .NET API ──(HTTP)──▶ Angular SPA
  RFID_GetProducts         InventoryStocks            GET /api/inventory-stocks
  RFID_InsInventoryStock   InventoryStockDetails      GET /api/inventory-stocks/{id}
                           InventoryStockProductSnapshots  GET /api/inventory-stocks/{id}/products
```

---

## Database

```
InventoryStocks                    InventoryStockDetails
──────────────────────────         ────────────────────────────
Id                INT PK           Id               INT PK
TenantId          INT FK           InventoryStockId INT FK → InventoryStocks.Id
StoreId           INT FK           ProductId        INT FK → Products.Id
Notes             NVARCHAR(2000)   UQ: (InventoryStockId, ProductId)
Created           DATETIME2
StockAtCount      INT NOT NULL     ← snapshot count, set by SP
FoundCount        INT NOT NULL     ← snapshot count, set by SP
MissingCount      INT NOT NULL     ← snapshot count, set by SP
SurplusCount      INT NOT NULL     ← snapshot count, set by SP

IX: (TenantId, StoreId)
IX: (TenantId, Created)


InventoryStockProductSnapshots
────────────────────────────────────────────────────
InventoryStockId  INT FK → InventoryStocks.Id  ┐ PK
ProductId         INT                           ┘
Code              NVARCHAR(50)
CustomBarcode     NVARCHAR(100) NULL
ShortCode         NVARCHAR(50)  NULL
CategoryName      NVARCHAR(200)
MetalType         INT
Purity            INT
GrossWeight       DECIMAL(9,3)  NULL
NetWeight         DECIMAL(9,3)  NULL
```

- `InventoryStocks` inherits `BaseEntity<int>` — no EF interceptors. `Created` set by SP via `SYSUTCDATETIME()`.
- `InventoryStockProductSnapshots` — immutable snapshot of all active products at scan time. Populated by SP inside the transaction. Enables historically-accurate reports after products are sold or deleted. No FK on `ProductId` so sold/deleted products don't block cascade.
- Snapshot count columns are `NOT NULL` — always populated by SP. Domain entity exposes them as non-nullable `int`.
- No soft delete. Scan records are immutable.
- EF global tenant filter applies to all reads via `ITenantEntity`.

---

## Stored Procedures

> **SP signatures are device-defined and must not be changed.**

### RFID_GetProducts

```sql
EXEC RFID_GetProducts  -- no parameters
```

Returns: `Id (=CONVERT(INT, CustomBarcode)), ProductId, Code, CustomBarcode, CategoryName, MetalType, Purity, GrossWeight, NetWeight, Price, State, StoreName`

- `Id` column = `CONVERT(INT, CustomBarcode)` — this is what the device uses to build the scan XML.
- Filters: active + non-deleted products. TenantId=1, StoreId=1 hardcoded.

### RFID_InsInventoryStock

```sql
EXEC RFID_InsInventoryStock @not = N'scan notes', @xmlstr = N'<MyData>...</MyData>'
```

XML payload:

```xml
<MyData>
  <Table><ProductId>101</ProductId></Table>
</MyData>
```

> **`<ProductId>` values are barcodes sent by the device.** The SP resolves them to DB ProductIds using **ShortCode-first matching, falling back to CustomBarcode** (tenant-scoped). If a scanned value matches a ShortCode it is used directly; if not, the SP looks for a matching CustomBarcode within the same tenant.

Transaction steps:

1. INSERT into `InventoryStocks` (TenantId=1, StoreId=1 hardcoded), `Created` = `SYSUTCDATETIME()`
2. Resolve scanned values → ProductIds (ShortCode match UNION CustomBarcode fallback), INSERT into `InventoryStockDetails`
3. INSERT all active store products into `InventoryStockProductSnapshots` (product details frozen at scan time)
4. Compute `StockAtCount`, `FoundCount`, `MissingCount`, `SurplusCount` from the two sets
5. UPDATE `InventoryStocks` with the four counts
6. Returns `InventoryStockId`

> **Edge case:** When `@xmlstr` is `NULL` or empty, the SP exits early without inserting anything. Old firmware that omits `@xmlstr` silently no-ops.

---

## API Endpoints

| Method | Path                                      | Auth              | Response                                  |
| ------ | ----------------------------------------- | ----------------- | ----------------------------------------- |
| `GET`  | `api/inventory-stocks`                    | Any authenticated | `PaginatedList<InventoryStockSummaryDto>` |
| `GET`  | `api/inventory-stocks/{id}`               | Any authenticated | `InventoryStockSummaryDto` / 404          |
| `GET`  | `api/inventory-stocks/{id}/products`      | Any authenticated | `PaginatedList<InventoryProductDto>` / 404 |

### Query Parameters — GET list

| Param        | Type        | Default          | Rule                |
| ------------ | ----------- | ---------------- | ------------------- |
| `pageNumber` | `int?`      | `1`              | >0                  |
| `pageSize`   | `int?`      | `10`             | 1–50                |
| `orderBy`    | `string?`   | `"Created desc"` | See sortable fields |
| `storeId`    | `int?`      | —                | >0 when provided    |
| `dateOn`     | `DateOnly?` | —                | UTC date filter     |

**Sortable fields:** `created`, `storeName` only.

### Query Parameters — GET products

| Param              | Type                     | Required | Notes                                       |
| ------------------ | ------------------------ | -------- | ------------------------------------------- |
| `inventoryStockId` | `int`                    | Yes      | Route param                                 |
| `productType`      | `InventoryScanProductType` | Yes    | `Found`, `Missing`, or `Surplus`            |
| `categoryName`     | `string?`                | No       | Contains filter on category name            |
| `metalType`        | `MetalType?`             | No       | Exact match on metal type                   |
| `pageNumber`       | `int?`                   | No       | Default 1                                   |
| `pageSize`         | `int?`                   | No       | Default 10, max 50                          |
| `orderBy`          | `string?`                | No       | Dynamic sort                                |
| `searchTerm`       | `string?`                | No       | Contains filter on product code             |

---

## DTOs

### InventoryStockSummaryDto

Used for **both** the list (`GET /`) and the detail (`GET /{id}`) responses.

`Id, StoreId, StoreName, Notes?, Created, ScannedCount`
`StockAtCount, FoundCount, MissingCount, SurplusCount, MatchPercentage`

All count fields are non-nullable. `MatchPercentage` is computed in the handler: `FoundCount / StockAtCount × 100`, capped at 100, rounded to 1 decimal. Yields `0` when `StockAtCount == 0`.

> `InventoryScanReportDto` exists in the codebase but is **not used** — the report endpoint returns `InventoryStockSummaryDto`.

### InventoryProductDto (used in products endpoint)

`Id, Code, ShortCode?, CategoryName, MetalType, Purity, GrossWeight?, NetWeight?, MainImageUrl?`

`MainImageUrl` is a signed CloudFront small-thumbnail URL, enriched post-query. `null` when product has no image.

**Product sets — `InventoryScanProductType` enum:**

| Value     | Definition                                                                                                                 |
| --------- | -------------------------------------------------------------------------------------------------------------------------- |
| `Found`   | Scanned ∩ Snapshot (active at scan time AND scanned) — sourced from `InventoryStockProductSnapshots`                       |
| `Missing` | Snapshot − Scanned (active at scan time but NOT scanned) — sourced from `InventoryStockProductSnapshots`                   |
| `Surplus` | Scanned − Snapshot (scanned but not in active snapshot) — sourced from `Products` with `IgnoreQueryFilters(["SoftDelete"])` |

Found/Missing product details come from `InventoryStockProductSnapshots` — frozen at scan time.
Surplus product details are fetched dynamically from `Products` (may be sold/deleted). Category name requires a navigation join; `OrderBy` on `categoryName` is rewritten to `Category.Name` in the handler.

**Count semantics — example:**

```
Store has 100 active products. 95 were scanned during the session.

  StockAtCount       = 100   (active products in DB for this store at scan time — snapshot)
  ScannedCount       =  95   (distinct product IDs received from RFID reader)
  FoundCount         =  90   (Scanned ∩ Snapshot)  → present in both system and shelf
  MissingCount       =  10   (Snapshot − Scanned)  → in system but not scanned → potential loss
  SurplusCount       =   5   (Scanned − Snapshot)  → scanned but not active at scan time
  MatchPercentage    =  90%  (FoundCount / StockAtCount × 100)
```

---

## Application Layer

- **Query:** `GetInventoryStocksQuery : QueryParamsBase, IQuery<PaginatedList<InventoryStockSummaryDto>>, ITenantScoped`
  - Filters: `StoreId?`, `DateOn?` (UTC day range on `Created`)
  - Reads snapshot counts directly from `InventoryStocks` — no dynamic product count computation
- **Validator:** `GetInventoryStocksQueryValidator`
- **Report query:** `GetInventoryScanReportQuery(int Id) : IQuery<InventoryStockSummaryDto>, ITenantScoped`
  - Returns same `InventoryStockSummaryDto` as list — counts are always non-nullable
  - `MatchPercentage` computed in handler, not stored
- **Products query:** `GetInventoryScanProductsQuery : QueryParamsBase, IQuery<PaginatedList<InventoryProductDto>>, ITenantScoped`
  - Checks existence of `InventoryStockId` first; returns 404 via `InventoryStockErrors.NotFound` if missing
  - Routes to `SnapshotQuery` (Found/Missing) or `SurplusQuery` based on `ProductType`
  - Enriches results with signed CloudFront image URLs post-query
- **Endpoint:** `public sealed class InventoryStocks : EndpointGroupBase`

---

## Frontend

### Routes (`/inventory`)

```
/inventory       → InventoryScanList   (lazy)
/inventory/:id   → InventoryScanReport (lazy)
```

### InventoryScanList

Pattern: `TableState<InventoryStockSummaryDto>` with filter form (`storeId`, `dateOn`).

Columns: Date, Store, Notes, Scanned, Active Stock, Found, Missing, Surplus, Match %

Row coloring (based on scan result):
- Perfect match (`stockAtCount == foundCount == scannedCount`) → `bg-green-50`
- Has missing → `bg-red-50`
- Has surplus → `bg-yellow-50`

Match severity: ≥90% → `success` | ≥70% → `warn` | >0% → `danger` | 0% → `secondary`

### InventoryScanReport

Pattern: `rxResource` for summary header + `TableState<InventoryProductDto>` for product table.

Summary cards (6 cards): Total Active, Total Scanned, Found, Missing, Surplus, Match %.
The Found / Missing / Surplus cards are **clickable** — clicking switches the active product set displayed in the table below.

Product table filter form: `categoryName` (text), `metalType` (select).
Clicking a product row opens a **product detail drawer** (keyed on `ShortCode`).

---

## Design Decisions

| Decision                              | Reason                                                                          |
| ------------------------------------- | ------------------------------------------------------------------------------- |
| Device writes via SP only             | Direct SQL is the existing device contract; changing requires firmware updates  |
| SP signatures unchanged               | `@not` / `@xmlstr` only — device-defined; adding params would break all devices |
| TenantId=1, StoreId=1 hardcoded in SP | Device sends no tenant/store context; single-tenant deployment                  |
| `<ProductId>` barcode matching        | ShortCode-first, fallback to tenant-scoped CustomBarcode; supports both legacy and new RFID tags |
| `InventoryStockProductSnapshots`      | Freezes active product set at scan time for historically-accurate reports       |
| Snapshot counts on `InventoryStocks`  | Avoids dynamic active-count query; counts are immutable after scan              |
| Non-nullable snapshot counts          | SP always populates counts; `NOT NULL` in DB, non-nullable in domain entity     |
| Same DTO for list and detail          | `InventoryStockSummaryDto` carries all summary fields — no separate report DTO needed |
| Paginated products endpoint           | Products per set can be large; separate endpoint avoids bloating the summary response |
| CloudFront image enrichment           | Post-query signed URL injection keeps snapshot data clean and storage-agnostic  |
| `BaseEntity<int>`, no soft delete     | SP bypasses EF; records are immutable audit entries                             |
| No caching                            | SP writes bypass EF pipeline; invalidation not feasible                         |

---

## File Map

| File                                                                                         | Purpose                          |
| -------------------------------------------------------------------------------------------- | -------------------------------- |
| `Domain/InventoryStocks/InventoryStock.cs`                                                   | Entity                           |
| `Domain/InventoryStocks/InventoryStockDetail.cs`                                             | Entity (scanned products)        |
| `Domain/InventoryStocks/InventoryStockProductSnapshot.cs`                                    | Entity (active product snapshot) |
| `Domain/InventoryStocks/InventoryStockErrors.cs`                                             | Error constants                  |
| `Infrastructure/Data/Configurations/InventoryStock{,Detail,ProductSnapshot}Configuration.cs` | EF config                        |
| `Infrastructure/Data/Migrations/20260412185206_AddRfidStoredProcedures.cs`                   | Migration (initial SPs)          |
| `Infrastructure/Data/Migrations/20260413113932_AddInventoryStockSnapshotCounts.cs`           | Migration (snapshot feature)     |
| `Infrastructure/Data/Scripts/RFID_SPs.sql`                                                   | SP script (reference copy)       |
| `Infrastructure/Data/Scripts/RFID_SPs_Secure.sql`                                            | SP script with tenant checks     |
| `Application/InventoryStocks/Common/InventoryStockSummaryDto.cs`                             | Summary DTO (list + detail)      |
| `Application/InventoryStocks/Common/InventoryProductDto.cs`                                  | Product DTO (products endpoint)  |
| `Application/InventoryStocks/Common/InventoryScanReportDto.cs`                               | Unused DTO (dead code)           |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQuery.cs`                  | Query + handler                  |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQueryValidator.cs`         | Validator                        |
| `Application/InventoryStocks/GetInventoryScanReport/GetInventoryScanReportQuery.cs`          | Query + handler                  |
| `Application/InventoryStocks/GetInventoryScanProducts/GetInventoryScanProductsQuery.cs`      | Query + handler (paginated sets) |
| `Api/Endpoints/InventoryStocks.cs`                                                           | Endpoints (3 routes)             |
| `features/inventory/inventory.routes.ts`                                                     | Routes                           |
| `features/inventory/inventory-scan-list/inventory-scan-list.{ts,html}`                       | List component                   |
| `features/inventory/inventory-scan-report/inventory-scan-report.{ts,html}`                   | Report component                 |
| `Api/Resources/Localization/AppTranslations.{tr,en,de}.json`                                 | Backend i18n                     |
| `public/assets/i18n/{tr-TR,en-US,de-DE}.json`                                                | Frontend i18n                    |
