# RFID Inventory Scan — Reference

---

## Architecture

```
RFID Device ──(SQL)──▶ SQL Server ──(EF Core)──▶ .NET API ──(HTTP)──▶ Angular SPA
  RFID_GetUsers            AspNetUsers                GET /api/InventoryStocks
  RFID_GetStores           Stores                     GET /api/InventoryStocks/{id}
  RFID_GetProducts         InventoryStocks            GET /api/InventoryStocks/{id}/products
  RFID_InsInventoryStock   InventoryStockDetails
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
  Created           datetimeoffset   ← set by SP via SYSDATETIMEOFFSET()
StockAtCount      INT NOT NULL
FoundCount        INT NOT NULL
MissingCount      INT NOT NULL
SurplusCount      INT NOT NULL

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

---

## Stored Procedures

> **SP signatures are device-defined and must not be changed.**

### RFID_GetUsers

```sql
EXEC RFID_GetUsers @DeviceId = 'topaloglu.c5.1', @TenantId = 1
```

Returns active (non-deleted) users for the given tenant: `Id, UserName`.  
Used by the RFID device to authenticate/identify the operator before scanning.

### RFID_GetStores

```sql
EXEC RFID_GetStores @DeviceId = 'topaloglu.c5.1', @TenantId = 1
```

Returns active (non-deleted) stores for the given tenant: `Id, Name`.  
Used by the RFID device to let the operator select which store to scan.

### RFID_GetProducts

```sql
EXEC RFID_GetProducts  -- no parameters
```

Returns: `Id (=CONVERT(INT, CustomBarcode)), ProductId, Code, CustomBarcode, CategoryName, MetalType, Purity, GrossWeight, NetWeight, Price, State, StoreName`

TenantId=1, StoreId=1 hardcoded.

### RFID_InsInventoryStock

```sql
EXEC RFID_InsInventoryStock @not = N'scan notes', @xmlstr = N'<MyData>...</MyData>'
```

```xml
<MyData>
  <Table><ProductId>101</ProductId></Table>
</MyData>
```

`<ProductId>` values are barcodes. Resolved via ShortCode-first match, fallback to tenant-scoped CustomBarcode.

Transaction steps:

1. INSERT `InventoryStocks` (TenantId=1, StoreId=1)
2. Resolve barcodes → ProductIds, INSERT `InventoryStockDetails`
3. INSERT active store products → `InventoryStockProductSnapshots`
4. Compute `StockAtCount`, `FoundCount`, `MissingCount`, `SurplusCount`
5. UPDATE `InventoryStocks` with counts
6. Returns `InventoryStockId`

> When `@xmlstr` is NULL or empty, SP exits early without inserting anything.

---

## API Endpoints

| Method | Path                                | Response                                   |
| ------ | ----------------------------------- | ------------------------------------------ |
| `GET`  | `api/InventoryStocks`               | `PaginatedList<InventoryStockSummaryDto>`  |
| `GET`  | `api/InventoryStocks/{id}`          | `InventoryStockSummaryDto` / 404           |
| `GET`  | `api/InventoryStocks/{id}/products` | `PaginatedList<InventoryProductDto>` / 404 |

All endpoints require authentication.

### GET list — query params

| Param        | Type        | Default          |
| ------------ | ----------- | ---------------- |
| `pageNumber` | `int?`      | `1`              |
| `pageSize`   | `int?`      | `10` (max 50)    |
| `orderBy`    | `string?`   | `"Created desc"` |
| `storeId`    | `int?`      | —                |
| `dateOn`     | `DateOnly?` | —                |

Sortable fields: `created`, `storeName`.

### GET products — query params

| Param              | Type                       | Notes                            |
| ------------------ | -------------------------- | -------------------------------- |
| `inventoryStockId` | `int`                      | Route param                      |
| `productType`      | `InventoryScanProductType` | `Found`, `Missing`, or `Surplus` |
| `categoryName`     | `string?`                  | Contains filter                  |
| `metalType`        | `MetalType?`               | Exact match                      |
| `searchTerm`       | `string?`                  | Contains filter on code          |
| `pageNumber`       | `int?`                     | Default 1                        |
| `pageSize`         | `int?`                     | Default 10, max 50               |
| `orderBy`          | `string?`                  | Dynamic sort                     |

---

## DTOs

### InventoryStockSummaryDto

Used for both the list and detail responses.

`Id, StoreId, StoreName, Notes?, Created, ScannedCount, StockAtCount, FoundCount, MissingCount, SurplusCount, MatchPercentage`

`MatchPercentage` = `FoundCount / StockAtCount × 100`, capped at 100, 1 decimal. `0` when `StockAtCount == 0`.

> `InventoryScanReportDto` exists in the codebase but is unused — the detail endpoint returns `InventoryStockSummaryDto`.

### InventoryProductDto

`Id, Code, ShortCode?, CategoryName, MetalType, Purity, GrossWeight?, NetWeight?, MainImageUrl?`

`MainImageUrl` — signed CloudFront small-thumbnail URL, null when no image.

**`InventoryScanProductType` enum:**

| Value     | Source                           | Definition         |
| --------- | -------------------------------- | ------------------ |
| `Found`   | `InventoryStockProductSnapshots` | Scanned ∩ Snapshot |
| `Missing` | `InventoryStockProductSnapshots` | Snapshot − Scanned |
| `Surplus` | `Products` (includes deleted)    | Scanned − Snapshot |

Count semantics:

```
StockAtCount    = active products at scan time (snapshot)
ScannedCount    = distinct products received from RFID reader
FoundCount      = Scanned ∩ Snapshot
MissingCount    = Snapshot − Scanned
SurplusCount    = Scanned − Snapshot
MatchPercentage = FoundCount / StockAtCount × 100
```

---

## Frontend

### Routes

```
/inventory       → InventoryScanList   (lazy)
/inventory/:id   → InventoryScanReport (lazy)
```

### InventoryScanList

`TableState<InventoryStockSummaryDto>` — filter: `storeId`, `dateOn`.

Row coloring: perfect match → `bg-green-50` | has missing → `bg-red-50` | has surplus → `bg-yellow-50`

Match severity: ≥90% → `success` | ≥70% → `warn` | >0% → `danger` | 0% → `secondary`

### InventoryScanReport

`rxResource` for summary + `TableState<InventoryProductDto>` for products.

Six summary cards (Total Active, Scanned, Found, Missing, Surplus, Match %). Found/Missing/Surplus cards are clickable — switches the active product set in the table.

Product table filters: `categoryName`, `metalType`. Clicking a row opens a product detail drawer (by `ShortCode`).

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
| `Application/InventoryStocks/Common/InventoryStockSummaryDto.cs`                             | Summary DTO                      |
| `Application/InventoryStocks/Common/InventoryProductDto.cs`                                  | Product DTO                      |
| `Application/InventoryStocks/Common/InventoryScanReportDto.cs`                               | Unused DTO                       |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQuery.cs`                  | Query + handler                  |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQueryValidator.cs`         | Validator                        |
| `Application/InventoryStocks/GetInventoryScanReport/GetInventoryScanReportQuery.cs`          | Query + handler                  |
| `Application/InventoryStocks/GetInventoryScanProducts/GetInventoryScanProductsQuery.cs`      | Query + handler                  |
| `Api/Endpoints/InventoryStocks.cs`                                                           | Endpoints                        |
| `features/inventory/inventory.routes.ts`                                                     | Routes                           |
| `features/inventory/inventory-scan-list/inventory-scan-list.{ts,html}`                       | List component                   |
| `features/inventory/inventory-scan-report/inventory-scan-report.{ts,html}`                   | Report component                 |
| `Api/Resources/Localization/AppTranslations.{tr,en,de}.json`                                 | Backend i18n                     |
| `public/assets/i18n/{tr-TR,en-US,de-DE}.json`                                                | Frontend i18n                    |
