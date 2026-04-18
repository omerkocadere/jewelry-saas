# RFID Inventory Scan — Reference

**Branch:** `feat-rfid` | **Stack:** .NET 10 / Angular 21

The RFID device connects directly to SQL Server via stored procedures. The web app is read-only via EF Core.

---

## Architecture

```
RFID Device ──(SQL)──▶ SQL Server ──(EF Core)──▶ .NET API ──(HTTP)──▶ Angular SPA
  RFID_GetProducts         InventoryStocks            GET /api/inventory-stocks
  RFID_InsInventoryStock   InventoryStockDetails      GET /api/inventory-stocks/{id}
                           InventoryStockProductSnapshots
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
Created           DATETIMEOFFSET
StockAtCount      INT NULL         ← snapshot count, set by SP
FoundCount        INT NULL         ← snapshot count, set by SP
MissingCount      INT NULL         ← snapshot count, set by SP
SurplusCount      INT NULL         ← snapshot count, set by SP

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

- `InventoryStocks` inherits `BaseEntity<int>` — no EF interceptors. `Created` set by SP via `SYSDATETIMEOFFSET()`.
- `InventoryStockProductSnapshots` — immutable snapshot of all active products at scan time. Populated by SP inside the transaction. Enables historically-accurate reports after products are sold or deleted. No FK on `ProductId` so sold/deleted products don't block cascade.
- Snapshot count columns are `NULL` for records created before this feature. Frontend shows `—` for those.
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

1. INSERT into `InventoryStocks` (TenantId=1, StoreId=1 hardcoded)
2. Resolve scanned values → ProductIds (ShortCode match UNION CustomBarcode fallback), INSERT into `InventoryStockDetails`
3. INSERT all active store products into `InventoryStockProductSnapshots` (product details frozen at scan time)
4. Compute `StockAtCount`, `FoundCount`, `MissingCount`, `SurplusCount` from the two sets
5. UPDATE `InventoryStocks` with the four counts
6. Returns `InventoryStockId`

> **Edge case:** When `@xmlstr` is `NULL` or empty, the SP exits early without inserting anything. Old firmware that omits `@xmlstr` silently no-ops.

---

## API Endpoints

| Method | Path                        | Auth              | Response                                  |
| ------ | --------------------------- | ----------------- | ----------------------------------------- |
| `GET`  | `api/inventory-stocks`      | Any authenticated | `PaginatedList<InventoryStockSummaryDto>` |
| `GET`  | `api/inventory-stocks/{id}` | Any authenticated | `InventoryScanReportDto` / 404            |

### Query Parameters — GET list

| Param        | Type      | Default          | Rule                |
| ------------ | --------- | ---------------- | ------------------- |
| `pageNumber` | `int?`    | `1`              | >0                  |
| `pageSize`   | `int?`    | `10`             | 1–50                |
| `orderBy`    | `string?` | `"Created desc"` | See sortable fields |
| `searchTerm` | `string?` | —                | 2–100 chars         |
| `storeId`    | `int?`    | —                | >0 when provided    |

**Sortable fields:** `created`, `storeName` only.

---

## DTOs

### InventoryStockSummaryDto

`Id, StoreName, Notes?, Created, ScannedCount`
`StockAtCount?, FoundCount?, MissingCount?, SurplusCount?, MatchPercentage?`

All count/percentage fields are nullable — `null` for records predating the snapshot feature.

### InventoryScanReportDto

Session: `Id, StoreName, StoreId, Notes?, Created`
Counts: `StockAtCount, TotalScanned, FoundCount, MissingCount, SurplusCount, MatchPercentage`
Sets: `FoundProducts[], MissingProducts[], UnknownProducts[]`

### InventoryProductDto (used in report sets)

`Id, Code, CustomBarcode?, ShortCode?, CategoryName, MetalType, Purity, GrossWeight?, NetWeight?`

**Report product sets — snapshot-based:**

| Set     | Definition                                                                                                                |
| ------- | ------------------------------------------------------------------------------------------------------------------------- |
| Found   | Scanned ∩ Snapshot (active at scan time AND scanned)                                                                      |
| Missing | Snapshot − Scanned (active at scan time but NOT scanned)                                                                  |
| Unknown | Scanned − Snapshot (scanned but not in active snapshot — fetched from Products with `IgnoreQueryFilters(["SoftDelete"])`) |

Found/Missing product details come from `InventoryStockProductSnapshots` — frozen at scan time.
Unknown product details are fetched dynamically from `Products` (may be sold/deleted).

**Count semantics — example:**

```
Store has 100 active products. 95 were scanned during the session.

  StockAtCount       = 100   (active products in DB for this store at scan time — snapshot)
  TotalScanned       =  95   (distinct product IDs received from RFID reader)
  FoundCount         =  90   (Scanned ∩ Snapshot)  → present in both system and shelf
  MissingCount       =  10   (Snapshot − Scanned)  → in system but not scanned → potential loss
  SurplusCount       =   5   (Scanned − Snapshot)  → scanned but not active at scan time
  MatchPercentage    =  90%  (FoundCount / StockAtCount × 100)
```

---

## Application Layer

- **Query:** `GetInventoryStocksQuery : QueryParamsBase, IQuery<PaginatedList<InventoryStockSummaryDto>>, ITenantScoped`
  - Reads snapshot counts directly from `InventoryStocks` — no dynamic product count computation
- **Validator:** `GetInventoryStocksQueryValidator`
- **Report query:** `GetInventoryScanReportQuery(int Id) : IQuery<InventoryScanReportDto>, ITenantScoped`
  - Loads product lists from `InventoryStockProductSnapshots` for Found/Missing
  - Falls back to dynamic computation for old records where snapshot is null
- **Endpoint:** `public sealed class InventoryStocks : EndpointGroupBase`

---

## Frontend

### Routes (`/inventory`)

```
/inventory       → InventoryScanList   (lazy)
/inventory/:id   → InventoryScanReport (lazy)
```

### InventoryScanList

Pattern: `TableState<InventoryStockSummaryDto>` with store filter.

Columns: Date, Store, Notes, Scanned, Active Stock, Found, Missing, Unknown, Match %

Match severity: ≥90% → `success` | ≥70% → `warn` | <70% → `danger` | null → `secondary`

### InventoryScanReport

Pattern: `rxResource` + `input.required<string>()` (Angular 21 route input binding).
Shows summary cards + tabbed p-tables: Found | Missing | Unknown.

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
| Nullable snapshot columns             | Old records predate the feature — shown as `—` in UI, no data loss              |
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
| `Application/InventoryStocks/Common/Inventory{StockSummary,ScanReport,Product}Dto.cs`        | DTOs                             |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQuery.cs`                  | Query + handler                  |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQueryValidator.cs`         | Validator                        |
| `Application/InventoryStocks/GetInventoryScanReport/GetInventoryScanReportQuery.cs`          | Query + handler                  |
| `Api/Endpoints/InventoryStocks.cs`                                                           | Endpoints                        |
| `features/inventory/inventory.routes.ts`                                                     | Routes                           |
| `features/inventory/inventory-scan-list/inventory-scan-list.{ts,html}`                       | List component                   |
| `features/inventory/inventory-scan-report/inventory-scan-report.{ts,html}`                   | Report component                 |
| `Api/Resources/Localization/AppTranslations.{tr,en,de}.json`                                 | Backend i18n                     |
| `public/assets/i18n/{tr-TR,en-US,de-DE}.json`                                                | Frontend i18n                    |
