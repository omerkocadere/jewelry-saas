# RFID Inventory Scan — Reference

**Branch:** `feat-rfid` | **Stack:** .NET 10 / Angular 21

The RFID device connects directly to SQL Server via stored procedures. The web app is read-only via EF Core.

---

## Architecture

```
RFID Device ──(SQL)──▶ SQL Server ──(EF Core)──▶ .NET API ──(HTTP)──▶ Angular SPA
  RFID_GetProducts         InventoryStocks            GET /api/inventory-stocks
  RFID_InsInventoryStock   InventoryStockDetails      GET /api/inventory-stocks/{id}
```

---

## Database

```
InventoryStocks               InventoryStockDetails
─────────────────────         ────────────────────────────
Id           INT PK           Id              INT PK
TenantId     INT FK           InventoryStockId INT FK → InventoryStocks.Id
StoreId      INT FK           ProductId        INT FK → Products.Id
Notes        NVARCHAR(2000)   UQ: (InventoryStockId, ProductId)
Created      DATETIMEOFFSET

IX: (TenantId, StoreId)
IX: (TenantId, Created)
```

- Inherits `BaseEntity<int>` — no EF interceptors. `Created` is set by SP via `SYSDATETIMEOFFSET()`.
- No soft delete. Scan records are immutable.
- EF global tenant filter applies to all reads via `ITenantEntity`.

---

## Stored Procedures

### RFID_GetProducts

```sql
EXEC RFID_GetProducts @TenantId INT = 1, @StoreId INT = NULL
```

Returns: `Id, Code, CustomBarcode, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State, StoreName`  
Filters: active + non-deleted products. `@StoreId NULL` = all stores.  
Device matches tags via `CustomBarcode`.

### RFID_InsInventoryStock

```sql
EXEC RFID_InsInventoryStock
    @not = N'scan notes',
    @xmlstr = N'<MyData><Table><ProductId>101</ProductId></Table></MyData>',
    @TenantId = 1,
    @StoreId = 1
```

XML payload:

```xml
<MyData>
  <Table><ProductId>101</ProductId></Table>
</MyData>
```

Inserts into `InventoryStocks`, then `SELECT DISTINCT` from `@xmlstr.nodes(...)` into `InventoryStockDetails`. Returns `InventoryStockId`. Wraps in `BEGIN TRANSACTION / SET XACT_ABORT ON`.

> **Param names `@not` / `@xmlstr` are device-defined and must not be renamed.**

> **Edge case:** When `@xmlstr` is `NULL` or empty, the SP exits early without creating a session or returning `InventoryStockId`. This is intentional — empty scans are not recorded. Old firmware that omits `@xmlstr` entirely will silently no-op.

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
`scannedCount`, `totalActiveInStore`, `matchPercentage` are post-pagination computations — not sortable.

---

## DTOs

### InventoryStockSummaryDto

`Id, StoreName, Notes?, Created, ScannedCount, TotalActiveInStore, MatchPercentage`

### InventoryScanReportDto

Session: `Id, StoreName, StoreId, Notes?, Created`  
Counts: `TotalActiveInStore, TotalScanned, FoundCount, MissingCount, UnknownCount, MatchPercentage`  
Sets: `FoundProducts[], MissingProducts[], UnknownProducts[]`

### InventoryProductDto (used in report sets)

`Id, Code, CustomBarcode?, CategoryName, MetalType, Purity, GrossWeight?, NetWeight?`

**Report product sets:**

| Set     | Definition                                                           |
| ------- | -------------------------------------------------------------------- |
| Found   | Scanned ∩ Active                                                     |
| Missing | Active − Scanned                                                     |
| Unknown | Scanned − Active (fetched with `IgnoreQueryFilters(["SoftDelete"])`) |

**Count semantics — example:**

```
Store has 100 active products. 95 were scanned during the session.

  TotalActiveInStore = 100   (active products in DB for this store)
  TotalScanned       =  95   (distinct product IDs received from RFID reader)
  FoundCount         =  90   (Scanned ∩ Active)  → present in both system and shelf
  MissingCount       =  10   (Active − Scanned)  → in system but not scanned → potential loss
  UnknownCount       =   5   (Scanned − Active)  → scanned but not active in system
                                                    (deleted / sold / belongs to another store)
  MatchPercentage    =  90%  (FoundCount / TotalActiveInStore × 100)
```

> `Unknown` is fetched with `IgnoreQueryFilters(["SoftDelete"])` so that physically present
> but previously deleted products are also captured.

---

## Application Layer

- **Query:** `GetInventoryStocksQuery : QueryParamsBase, IQuery<PaginatedList<InventoryStockSummaryDto>>, ITenantScoped`
  - Pre-fetches active counts per store → `Select` → `OrderBy` → `ToPaginatedListAsync` → maps in memory
- **Validator:** `GetInventoryStocksQueryValidator` — validates `StoreId`, `PageNumber`, `PageSize`, `SearchTerm`
- **Report query:** `GetInventoryScanReportQuery(int Id) : IQuery<InventoryScanReportDto>, ITenantScoped`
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

```typescript
this.inventoryTable
  .withFilter(this.filterForm)
  .connectSource((f, args) => this.api.getInventoryStockList(f.storeId ?? undefined, ...args));
```

Match severity: ≥90% → `success` | ≥70% → `warn` | <70% → `danger`

### InventoryScanReport

Pattern: `rxResource` + `input.required<string>()` (Angular 21 route input binding).  
Shows summary cards + tabbed p-tables: Found | Missing | Unknown.

---

## Design Decisions

| Decision                           | Reason                                                                         |
| ---------------------------------- | ------------------------------------------------------------------------------ |
| Device writes via SP only          | Direct SQL is the existing device contract; changing requires firmware updates |
| `@not` / `@xmlstr` param names     | Device-defined; renaming breaks all existing devices                           |
| Defaults `@TenantId=1, @StoreId=1` | Backward compat for older firmware calling SP without params                   |
| `BaseEntity<int>`, no soft delete  | SP bypasses EF; records are immutable audit entries                            |
| No caching                         | SP writes bypass EF pipeline; invalidation not feasible                        |
| Match % post-pagination            | Avoids correlated subquery; pre-fetched store count dict used instead          |
| `DISTINCT` + DB unique constraint  | Two-layer deduplication for duplicate RFID reads in one session                |

---

## File Map

| File                                                                                  | Purpose                        |
| ------------------------------------------------------------------------------------- | ------------------------------ |
| `Domain/InventoryStocks/InventoryStock.cs`                                            | Entity                         |
| `Domain/InventoryStocks/InventoryStockDetail.cs`                                      | Entity                         |
| `Domain/InventoryStocks/InventoryStockErrors.cs`                                      | Error constants                |
| `Infrastructure/Data/Configurations/InventoryStock{,Detail}Configuration.cs`          | EF config                      |
| `Infrastructure/Data/Migrations/20260412185206_AddRfidStoredProcedures.cs`            | Migration                      |
| `Infrastructure/Data/Scripts/RFID_SPs.sql`                                            | Backward-compat SP script      |
| `Infrastructure/Data/Scripts/RFID_SPs_Secure.sql`                                     | Strict SP script (no defaults) |
| `Application/InventoryStocks/Common/Inventory{StockSummary,ScanReport,Product}Dto.cs` | DTOs                           |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQuery.cs`           | Query + handler                |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQueryValidator.cs`  | Validator                      |
| `Application/InventoryStocks/GetInventoryScanReport/GetInventoryScanReportQuery.cs`   | Query + handler                |
| `Api/Endpoints/InventoryStocks.cs`                                                    | Endpoints                      |
| `features/inventory/inventory.routes.ts`                                              | Routes                         |
| `features/inventory/inventory-scan-list/inventory-scan-list.{ts,html}`                | List component                 |
| `features/inventory/inventory-scan-report/inventory-scan-report.{ts,html}`            | Report component               |
| `Api/Resources/Localization/AppTranslations.{tr,en,de}.json`                          | Backend i18n                   |
| `public/assets/i18n/{tr-TR,en-US,de-DE}.json`                                         | Frontend i18n                  |
