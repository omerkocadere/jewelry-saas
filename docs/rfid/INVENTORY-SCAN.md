# Inventory Scan

This document describes the two parallel inventory scan systems in KuyumSmart:
RFID scan (existing, atomic, single-user) and QR scan (new, multi-user, with lifecycle).

> **Critical rule**: RFID and QR scan flows are completely independent. They never
> interact at the SP, command, or query layer. The same store can have an active
> RFID scan AND an active QR scan in parallel without conflict.

---

## 1. RFID Scan

### Architecture

Three clients, two APIs, one database. The handheld talks to both APIs — never to SQL.

```
                      ┌───────────────────┐
                      │  RFID handheld    │
                      └─────────┬─────────┘
                    scan session│  │product image
                       (HTTP)   │  │   (HTTP)
              ┌─────────────────┘  └─────────────────┐
              ▼                                      ▼
  ┌───────────────────────┐              ┌───────────────────────┐         ┌─────────────┐
  │ rfid.kuyumsmart.com.tr│              │ app.kuyumsmart.com.tr │◀─HTTP───│ Angular SPA │
  │ device API            │              │ THIS repo             │         └─────────────┘
  │ (separate repository) │              │                       │
  └───────────┬───────────┘              └───────────┬───────────┘
              │ EXEC RFID_*                          │ EF Core
              └──────────────────┬───────────────────┘
                                 ▼
                        ┌────────────────┐
                        │   SQL Server   │
                        └────────────────┘
```

| Path | Served by | What it does |
| --- | --- | --- |
| Handheld → `rfid.` | the device API — a **separate repository** | Runs the `RFID_*` procedures: opens a scan session, closes it with the scanned tags |
| Handheld → `app.` | this repository | One endpoint only: the product-image redirect ([§ Product photo on the device](#product-photo-on-the-device)) |
| SPA → `app.` | this repository | Reads the `InventoryStocks` aggregate for the reports UI |

This repository owns the stored procedures (`RFID_SPs.sql`) but **never calls them** — the device API
does. So the procedure signatures are a contract with that service, not with the hardware.

**The migrations deploy the procedures.** `RFID_SPs.sql` and `QR_SPs.sql` hold each procedure's current text; the
migration that changes a procedure `CREATE OR ALTER`s it with that text, in the same transaction as the schema it
writes (`TenantOwnedChildTables`, 2026-10-30, deploys all seven). The device API is not behind `app_offline`, so a
procedure and the columns it writes never ship apart. A change to a procedure is a new migration carrying the new
text; `ProcedureScriptsTests` migrates a database and fails while any deployed procedure differs from its script.
Every row a procedure adds to a scan's tables names the scan's `TenantId`: each table is held to its scan by
`(TenantId, InventoryStockId)`.

> Changing a parameter, or the shape of a result set, breaks that service. See the note at the top of
> `RFID_SPs.sql` before editing.

### Scan Lifecycle

A scan has two distinct phases separated by the physical act of reading tags.

```
┌──────────────────────────────────────────────────────────────────────────────────┐
│  PHASE 1 — SCAN OPEN                                                             │
│                                                                                  │
│  Operator                RFID Device               device API                   │
│  ──────────              ───────────               ──────────                   │
│                          (HTTP)                    (executes the SP)             │
│  Select store            (optional category                                      │
│  (+ opt. category) &      via RFID_GetCategories)                                │
│  tap "Start"   ────────▶ RFID_GetProductSnapshot(@TenantId, @StoreId,           │
│                                                   @CategoryId?)                  │
│                                    │                                             │
│                                    │  1. INSERT InventoryStocks row (+ Category) │
│                                    │  2. INSERT Kind=1 (Stock) snapshots         │
│                                    │     for every Active product in store        │
│                                    │     (narrowed to @CategoryId when set)       │
│                                    │  3. SET StockAtCount = rows inserted         │
│                                    │                                             │
│                          ◀─────────┘  Result 1: InventoryStockId                │
│                                        Result 2: product list                    │
│                                                  (Code, ProductId, EPC,          │
│                                                   Gross/NetWeight, IsInStock=1,  │
│                                                   ShortCode, Purity,             │
│                                                   CategoryName, StoreName)       │
└──────────────────────────────────────────────────────────────────────────────────┘
                                    │
                          Operator walks the store
                          and reads all RFID tags
                          (seconds → minutes)
                                    │
┌──────────────────────────────────────────────────────────────────────────────────┐
│  PHASE 2 — SCAN CLOSE                                                            │
│                                                                                  │
│  RFID Device                                      device API                    │
│  ───────────                                      ──────────                    │
│  (HTTP)                                           (executes the SP)             │
│  RFID_InsInventoryStock(@id, @tagsJson) ────────▶                               │
│                                                    1. Resolve EPCs → ProductIds  │
│                                                       (INSERT InventoryStockDetails) │
│                                                    2. INSERT Kind=2 (Surplus)   │
│                                                       snapshots for products     │
│                                                       scanned but NOT in Stock   │
│                                                       (captures live Store+State) │
│                                                    3. UPDATE counts in one pass  │
│                                                       (Found, Missing, Surplus,  │
│                                                        TagsScanned)              │
│                          (no result set)          ◀──────────────────────────── │
└──────────────────────────────────────────────────────────────────────────────────┘
                                    │
┌──────────────────────────────────────────────────────────────────────────────────┐
│  PHASE 3 — REVIEW (Angular SPA)                                                  │
│                                                                                  │
│  Operator opens /inventory/:id                                                   │
│  GET api/InventoryStocks/:id          → InventoryStockReportDto                 │
│  GET api/InventoryStocks/:id/products → PaginatedList<InventoryProductDto>       │
│    ?type=Found|Missing|Surplus                                                   │
└──────────────────────────────────────────────────────────────────────────────────┘
```

### Why two result sets from `RFID_GetProductSnapshot`?

Result 1 gives the device the `InventoryStockId` it must pass back to `RFID_InsInventoryStock`.
Result 2 gives the device the product list it uses to cross-reference against scanned EPCs on-device.

**`IsInStock` in Result 2 is always `1`.** The snapshot only contains `State = Active` products, so every row is by definition "in stock" at scan-open. The column is kept because the device-defined shape has always carried it — its value will never be `0`.

**Result 2 columns are matched by name, not position.** The device service maps them by column name, so adding a column or changing the order is safe; **renaming** one is not — the field arrives empty on the device instead of raising an error, which is a silent failure. New columns are still appended rather than inserted mid-list — it costs nothing and keeps the shape stable for any consumer that predates the name mapping. Every column is read straight off the snapshot row, so the values are the ones frozen at scan-open.

**`ShortCode` is the last column of Result 2** and is what the device uses to display the product photo (see below). It is nullable — legacy products without a short code return `NULL`, and the device should fall back to a placeholder.

### Product photo on the device

The device shows a product's picture through one endpoint with no user session, gated by the fleet's device key:

```
GET /api/Products/image/{shortCode}?size=medium
→ 302 Found
  Location: https://<cdn>/product-images/{tenantId}/{productId}/{imageId}_medium.webp?Signature=…
```

| Aspect       | Behaviour                                                                                                                     |
| ------------ | ----------------------------------------------------------------------------------------------------------------------------- |
| Lookup key   | `ShortCode` from Result 2 of `RFID_GetProductSnapshot`. The device maps a scanned EPC → `ProductId` → `ShortCode` locally.     |
| `size`       | `small` (160px) · `medium` (640px, default) · `large` (1600px). Case-insensitive. `source` is rejected with 400.               |
| Which image  | The product's primary image (lowest `DisplayOrder`). Products with no image return 404.                                        |
| Response     | `302` to a CloudFront signed URL. The signature is pinned to end-of-UTC-day, so the target is stable and cacheable all day.    |
| Auth         | No user session; `DeviceKeyEndpointFilter` requires the one fleet-wide `X-Device-Key` (`DeviceAuthOptions`), which names no tenant. Rate-limited by `RateLimitPolicies.PublicImage` (240 req/min/IP — sized so several terminals counting stock behind one NAT'd store IP don't trip it). |
| Visibility   | No public-visibility gate — Draft and non-public stock resolve too, which is the point for an inventory device.                |

**Why `ShortCode` and not `EPC`.** The EPC is deterministic and sequential (`4B535{tenantId:D5}0000{productId:D10}`), so an anonymous EPC-addressed endpoint could be walked to scrape every tenant's catalog imagery. `ShortCode` is Sqids-encoded, so it is not found by walking numbers — but it is obfuscation, not a secret (fixed alphabet, no key: `docs/platform/TENANT-ISOLATION.md`). The device key in front of it is one secret compiled into the one APK every tenant runs, so it keeps the endpoint from answering anyone who merely knows the URL, and authenticates no tenant. Per-tenant keys are not built ([RFID-DEVICE-PRODUCT-IMAGE.md](RFID-DEVICE-PRODUCT-IMAGE.md) §2.2).

On Android any standard client follows the redirect with no extra code:

```kotlin
Glide.with(context)
    .load("$apiBase/api/Products/image/$shortCode?size=medium")
    .into(imageView)
```

Handler: [`GetProductImageQuery`](../src/backend/Application/Products/GetProductImage/GetProductImageQuery.cs) · endpoint: [`Api/Endpoints/Products.cs`](../src/backend/Api/Endpoints/Products.cs).

### Source of Truth

| Concern                | File                                                                                                                                                                                                                                                                                                                                                                                                          |
| ---------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| RFID stored procedures | [`src/backend/Infrastructure/Data/Scripts/RFID_SPs.sql`](../src/backend/Infrastructure/Data/Scripts/RFID_SPs.sql)                                                                                                                                                                                                                                                                                             |
| QR stored procedures   | [`src/backend/Infrastructure/Data/Scripts/QR_SPs.sql`](../src/backend/Infrastructure/Data/Scripts/QR_SPs.sql)                                                                                                                                                                                                                                                                                                 |
| Entities               | [`InventoryStock`](../src/backend/Domain/InventoryStocks/InventoryStock.cs) · [`InventoryStockDetail`](../src/backend/Domain/InventoryStocks/InventoryStockDetail.cs) · [`InventoryStockProductSnapshot`](../src/backend/Domain/InventoryStocks/InventoryStockProductSnapshot.cs)                                                                                                                             |
| EF configurations      | [`InventoryStockConfiguration`](../src/backend/Infrastructure/Data/Configurations/InventoryStockConfiguration.cs) · [`InventoryStockDetailConfiguration`](../src/backend/Infrastructure/Data/Configurations/InventoryStockDetailConfiguration.cs) · [`InventoryStockProductSnapshotConfiguration`](../src/backend/Infrastructure/Data/Configurations/InventoryStockProductSnapshotConfiguration.cs)           |
| DTOs                   | [`InventoryStockReportDto`](../src/backend/Application/InventoryStocks/Common/InventoryStockReportDto.cs) · [`PurityBreakdownDto`](../src/backend/Application/InventoryStocks/Common/PurityBreakdownDto.cs) · [`InventoryProductDto`](../src/backend/Application/InventoryStocks/Common/InventoryProductDto.cs) · [`QrScanLiveDto`](../src/backend/Application/InventoryStocks/Common/QrScanLiveDto.cs) · [`ParticipantSummaryDto`](../src/backend/Application/InventoryStocks/Common/ParticipantSummaryDto.cs) |
| Endpoints              | [`Api/Endpoints/InventoryStocks.cs`](../src/backend/Api/Endpoints/InventoryStocks.cs)                                                                                                                                                                                                                                                                                                                         |
| Frontend               | [`src/angular/src/app/features/inventory/`](../src/angular/src/app/features/inventory/)                                                                                                                                                                                                                                                                                                                           |

### Participant names

`ParticipantSummaryDto.DisplayName` arrives **empty from SQL** and is filled in memory by
[`ParticipantEnrichment.WithNames`](../src/backend/Application/InventoryStocks/Common/ParticipantEnrichment.cs),
which all four projecting queries call — `GetInventoryStocksQuery`, `GetInventoryScanReportQuery`,
`GetInventoryScanProductsQuery` and `GetQrScanLiveQuery`.

It used to be concatenated in SQL through the participant's user navigation (a Mapster config, now
deleted). That navigation carries the soft-delete query filter, so one member of staff leaving blanked
every participant tag, avatar name and "scanned by" cell at once. The queries now project `UserId` /
`ScannedByUserId` and resolve names afterwards through `UserNameExtensions.ResolveAsync`, which lifts
`SoftDelete` on `Users` alone. A departed participant keeps their name and arrives with `IsDeleted: true`,
which the UI marks with a small trash icon.

> **The scan report's header name is still resolved *via the participant list*, not off `CreatedBy`.**
> An RFID scan whose creator never joined as a participant leaves `DisplayName` empty, and the report
> reads that blank as "RFID terminal". Resolving `CreatedBy` directly would silently retire that label.

`ScannedByUserName` is consequently no longer a SQL column on the scan-product list, so it cannot be a
sort key — the report template does not offer it as one.

### Stored Procedures

| SP                          | Purpose                                                                                                                                                                                                                                                    |
| --------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `RFID_GetUsers`             | Operator login on the device — returns active users for a tenant.                                                                                                                                                                                          |
| `RFID_GetStores`            | Store selection on the device — returns active stores for a tenant.                                                                                                                                                                                        |
| `RFID_GetCategories`        | Category selection on the device — returns the (global) category catalog (`Id`, `Name`, ordered by `DisplayOrder, Code`) so the operator can optionally scope a scan to one category. Mirrors `RFID_GetStores`.                                            |
| `RFID_GetGoldKarats`        | Karat (ayar) selection on the device — returns the fixed gold karat catalog (`Id` = numeric karat, `Name` = label; 8K–24K) so the operator can optionally scope a scan to one gold karat. Karats are a static enum (hardcoded `VALUES`), not a DB table; silver is out of scope.                                             |
| `RFID_GetProductSnapshot`   | Opens a scan session: creates `InventoryStocks` row + per-product snapshot. Returns the new ID + product list for the device to diff against scanned tags (Result 2 ends with `ShortCode`, the key for the product-photo endpoint). Optional trailing `@CategoryId` (`NULL` = whole store) narrows the Stock baseline to one category and freezes `CategoryId`/`CategoryName` on the header; optional trailing `@Purity` (`NULL` = all karats; guarded to gold 8–24, `THROW 50003`) does the same for a single gold karat, frozen as `Purity`. `@CategoryId` and `@Purity` are independent (both may be set → intersection). RFID parity with the QR scopes. |
| `RFID_GetProducts`          | Legacy device-defined SP. Returns full product list (TenantId/StoreId hardcoded).                                                                                                                                                                          |
| `RFID_InsInventoryStock`    | Legacy device-defined SP. Closes a scan session: resolves scanned barcodes, populates details, computes counts.                                                                                                                                            |
| `QR_FinalizeInventoryStock` | QR-flow only SP. Closes a QR scan session: captures `StateAtClose` for every Stock snapshot, materialises Surplus rows, computes Found/Missing/Surplus/StateChanged buckets and weights, writes summary to scan header. Called by `FinalizeQrScanCommand`. |

> Signatures are device-defined — never change parameter names, order, or types.

### Count Semantics

`InventoryStocks` aggregates are computed once at scan close in `RFID_InsInventoryStock`:

| Field                        | Meaning                                                                                                                                                                          |
| ---------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `StockAtCount`               | Active products in the snapshot at scan-open (`Products.State = Active`). **Always `0` for QR scans** — QR flow takes no opening snapshot; use `QrScanLiveDto.TotalProducts` (SSE `initial-state`) for QR progress display. |
| `TagsScanned`                | Total `InventoryStockDetails` rows for the scan (RFID: all rows since unresolvable EPCs are discarded by INNER JOIN before insert; QR: same — ProductId is always set on insert) |
| `FoundCount`                 | Snapshot rows with `Kind = Stock` whose `ProductId` was scanned, **excluding** state-changed rows                                                                                |
| `MissingCount`               | Snapshot rows with `Kind = Stock` whose `ProductId` was **not** scanned, **excluding** state-changed rows                                                                        |
| `SurplusCount`               | Snapshot rows with `Kind = Surplus` (scanned product not in opening snapshot)                                                                                                    |
| `StateChangedCount`          | Snapshot rows with `Kind = Stock` whose `StateAtClose` is not `Active` (see §1.1)                                                                                                |
| `MatchPercentage` (DTO only) | `FoundCount / StockAtCount × 100`, capped at 100 (1 decimal); `0` when `StockAtCount = 0` — computed expression-bodied property on the DTO                                       |

### `InventoryStockProductSnapshot` is the single source of truth

Every scan persists **two flavors** of snapshot rows, distinguished by the `Kind` column ([`SnapshotKind`](../src/backend/Domain/InventoryStocks/SnapshotKind.cs)):

| `Kind`    | When written                                                                                               | Captures                                                                                                                                                               |
| --------- | ---------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Stock`   | At scan-open by `RFID_GetProductSnapshot` for every active product of the scanned store.                   | Frozen product attributes at scan-open. `State` is always `Active`. `StoreId` / `StoreName` reflect scan-time store. `ImageKey` is the primary image key at scan-open. |
| `Surplus` | At scan-close by `RFID_InsInventoryStock` for every scanned product **not already** in the Stock snapshot. | **Live** product attributes at scan-close — `StoreId`, `StoreName`, `State`, and `ImageKey` reflect the current value of the product at close time.                    |

The primary key is `(InventoryStockId, ProductId)`; this stays unique because Surplus is only inserted for products absent from Stock. Snapshot rows carry `TenantId` for direct EF tenant filtering (no parent join needed), held to the scan by the pair `(TenantId, InventoryStockId)`, whose foreign-key index `IX_InventoryStockProductSnapshots_TenantId_InventoryStockId` serves the tenant filter too. An additional composite index `(InventoryStockId, Kind)` accelerates the per-bucket queries.

**`ImageKey` denormalization:** `InventoryStockProductSnapshot` stores the product's primary image key (`varchar(500)`, nullable) at insert time. All four insertion paths populate it: `RFID_GetProductSnapshot`, `RFID_InsInventoryStock`, `QR_FinalizeInventoryStock`, and `StartQrScanCommand` raw SQL. This eliminates the join back to `ProductImages` in `GetInventoryScanProductsQuery`, which previously required a correlated subquery or a second round-trip per page. `MainImageUrl` in `InventoryProductDto` is derived from `ImageKey` via `ICloudfrontSigningService` in the `Handle()` enrichment loop, never exposed directly in the JSON response (`ImageKey` carries `[JsonIgnore]`).

### Why does `Kind` exist?

A single table (`InventoryStockProductSnapshots`) serves two purposes, separated by the `Kind` discriminator:

| `Kind`        | Written by                             | Meaning                                                                                                                                 |
| ------------- | -------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| `1 — Stock`   | `RFID_GetProductSnapshot` at scan-open | "These products were Active in this store when the scan started" — frozen baseline                                                      |
| `2 — Surplus` | `RFID_InsInventoryStock` at scan-close | "This EPC was physically read but was **not in the baseline**" — surplus (e.g. transferred to another store, already Sold, still Draft) |

The statistics are built directly on top of this split:

```
Found        =  Kind=1  ∩  ProductId appears in scanned details ∩ StateAtClose is Active (or NULL)
Missing      =  Kind=1  ∩  ProductId does NOT appear in scanned details ∩ StateAtClose is Active (or NULL)
Surplus      =  Kind=2  (by definition absent from baseline)
StateChanged =  Kind=1  ∩  StateAtClose IS NOT NULL AND != Active
```

The Surplus row's extra value is that it captures the product's **current** `StoreId`, `StoreName`, and `State` at scan-close time — so six months later when reviewing the report you can still see "this surplus product is currently `Sold` and registered in store X". That context is not available from Kind=1 rows because Kind=1 only holds products that were already in that store's baseline.

### Worked example — what the tables look like after a scan

```
SCAN OPEN  ─  RFID_GetProductSnapshot (store "Merkez", 3 active products)
──────────────────────────────────────────────────────────────────────────
InventoryStocks: Id=42, StoreId=1, StockAtCount=3

InventoryStockProductSnapshots (Kind = 1 ▸ Stock):
  (42, P-101, Kind=Stock, State=Active,  Store="Merkez")   ← frozen baseline
  (42, P-102, Kind=Stock, State=Active,  Store="Merkez")
  (42, P-103, Kind=Stock, State=Active,  Store="Merkez")

       │
       │  Operator physically reads tags with the handheld reader
       │  Tags found in the store: P-101, P-102, P-999, P-555
       ▼

SCAN CLOSE  ─  RFID_InsInventoryStock
──────────────────────────────────────────────────────────────────────────
InventoryStockDetails (one row per unique EPC):
  (42, ProductId=101)   resolved ✓
  (42, ProductId=102)   resolved ✓
  (42, ProductId=999)   resolved ✓  ← product exists but was NOT in opening snapshot
  (42, ProductId=555)   resolved ✓  ← same

InventoryStockProductSnapshots — NEW rows added (Kind = 2 ▸ Surplus):
  (42, P-999, Kind=Surplus, State=Sold,  Store="Depo")    ← live state at close
  (42, P-555, Kind=Surplus, State=Draft, Store="Merkez")  ← live state at close
  ↑ P-103 is NOT in this set — it wasn't scanned (MissingCount)

Final counts written to InventoryStocks:
  TagsScanned  = 4   (all 4 EPCs resolved to a product)
  FoundCount   = 2   (P-101, P-102 — in Stock AND scanned)
  MissingCount = 1   (P-103 — in Stock but NOT scanned)
  SurplusCount = 2   (P-999, P-555 — scanned but NOT in Stock)
```

Key insight: the Surplus snapshot captures the product's **live** `StoreId` and `State` at the moment of scan-close, not the opening store. So a Surplus row may legitimately show `State = Sold` or a completely different store — that is the intended signal: "this tag was here physically but this product no longer belongs here".

`InventoryScanProductType` drives the `/products` endpoint:

| Value          | Source set                                                                                                |
| -------------- | --------------------------------------------------------------------------------------------------------- |
| `Found`        | `Snapshots` where `Kind = Stock` AND `ProductId` ∈ scanned details AND `StateAtClose` is Active (or NULL) |
| `Missing`      | `Snapshots` where `Kind = Stock` AND `ProductId` ∉ scanned details AND `StateAtClose` is Active (or NULL) |
| `Surplus`      | `Snapshots` where `Kind = Surplus` (live store + state captured at scan-close)                            |
| `StateChanged` | `Snapshots` where `Kind = Stock` AND `StateAtClose` is not `Active`                                       |

Queries hit only `InventoryStockProductSnapshots` and `InventoryStockDetails` — no live join against `Products` is required, so Surplus rows remain stable even after the underlying product is moved, sold, or soft-deleted. The `/products` endpoint additionally accepts `storeId` and `state` filters which are intended for the Surplus tab.

### Known Limitation — Race Condition Between Scan-Open and Scan-Close

There is no lock or isolation mechanism between the two SP phases. Because the scan window spans real time (operator physically walks the store), product state can change between `RFID_GetProductSnapshot` and `RFID_InsInventoryStock`:

| Change during scan window                                                  | Observed symptom                                                                                                                                       |
| -------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Product moved **into** the scanned store (or activated) after scan-open    | Tag is read → product is absent from Stock snapshot → classified as **Surplus** even though it is now `Active` in this store                           |
| Product moved **out of** the scanned store after scan-open                 | Tag is still physically present → product IS in Stock snapshot → classified as **Found** even though it is digitally in another store at scan-close    |
| Product state changed (Active → Sold / Archived / Deleted) after scan-open | Snapshot baseline still has it; tag may or may not be physically present. The StateChanged restoration (§1.1) classifies these rows as `StateChanged`. |

**Impact:** low probability (scan sessions are typically seconds-to-minutes). The state-change case is now correctly classified — see §1.1. The store-move cases remain an accepted trade-off.

Code-level notes are in [`RFID_SPs.sql`](../src/backend/Infrastructure/Data/Scripts/RFID_SPs.sql) (Stock snapshot INSERT comment) and [`InventoryStockProductSnapshot.cs`](../src/backend/Domain/InventoryStocks/InventoryStockProductSnapshot.cs) (`State` property XML doc).

### 1.1 StateChanged Race Condition Handling (Restored)

A product's state can change between Phase 1 (snapshot) and Phase 2 (close). If it
changes (Active → Sold/Archived) and Phase 2 doesn't find its RFID tag, the product
was incorrectly classified as Missing.

The restoration:

- `InventoryStockProductSnapshot.StateAtClose` (enum?) — captures the live state
  at scan-close for Kind=Stock rows.
- `InventoryStock.StateChangedCount`, `InventoryStock.StateChangedGrossWeightTotal`
  — totals over Stock snapshots where `StateAtClose != Active`.
- `RFID_InsInventoryStock` SP step 2.5 — UPDATE statement that populates StateAtClose
  from the live Products table.
- Identity now: `StockAtCount = FoundCount + MissingCount + StateChangedCount`.
- Weight identity: `StockGrossWeightTotal = FoundGrossWeightTotal +
MissingGrossWeightTotal + StateChangedGrossWeightTotal`.

The report UI shows a 7th summary card "Durumu Değişti" (StateChanged) — clickable,
filters the product detail table to those snapshots.

### API Endpoints

All require authentication. See [`Api/Endpoints/InventoryStocks.cs`](../src/backend/Api/Endpoints/InventoryStocks.cs) for the live signatures.

| Method | Path                                   | Auth                   | Returns                                    |
| ------ | -------------------------------------- | ---------------------- | ------------------------------------------ |
| `GET`  | `api/inventorystocks`                  | TenantAdmin/StockOfficer | `PaginatedList<InventoryStockReportDto>`   |
| `GET`  | `api/inventorystocks/{id}`             | TenantAdmin/StockOfficer | `InventoryStockReportDto` / 404            |
| `GET`  | `api/inventorystocks/{id}/products`    | TenantAdmin/StockOfficer | `PaginatedList<InventoryProductDto>` / 404 |
| `POST` | `api/inventorystocks/qr/start`         | Required               | `int` (new scan ID) / 404                  |
| `POST` | `api/inventorystocks/qr/{id}/join`     | Required               | 204 / 404                                  |
| `POST` | `api/inventorystocks/qr/{id}/items`    | Required               | 204 / 404                                  |
| `GET`  | `api/inventorystocks/qr/{id}/events`   | Required               | SSE stream (`QrScanLiveDto` initial-state) |
| `POST` | `api/inventorystocks/qr/{id}/finalize` | Required (owner/admin) | 204 / 404                                  |
| `POST` | `api/inventorystocks/qr/{id}/cancel`   | Required (owner/admin) | 204 / 404                                  |

List sortable fields: `created`, `storeName`. Default: `Created desc`. Page size capped at 50.

### Frontend

| Route            | Component                                                                               |
| ---------------- | --------------------------------------------------------------------------------------- |
| `/inventory`     | [`inventory-scan-list`](../src/angular/src/app/features/inventory/inventory-scan-list/)     |
| `/inventory/:id` | [`inventory-scan-report`](../src/angular/src/app/features/inventory/inventory-scan-report/) |

**List:** `TableState<InventoryStockReportDto>`. Filters: `storeId`, `dateOn`, `scanTypes` (multiselect RFID/QR), `statuses` (multiselect Open/Closed/Canceled), `scannedByUserIds` (multiselect; matches any participant — unified for both RFID and QR). Columns: ID, Date, Scan Type + Status badge, **Scope**, Store, Scanned By (chips with scansCount), StockAt, TotalScanned, Found, Missing, **StateChanged**, Surplus, Match%. The **Scope** column renders the scan's `categoryName` and/or `purity` (gold karat) as tags when set, otherwise the localized "All Store" label (`inventory.scope.allStore`) — so whole-store scans show "All Store" while scoped scans show a category chip and/or a karat chip (the two scopes are independent, so both may appear). Row coloring — perfect match (stockAtCount > 0, all scanned, no surplus): green; missingCount > 0: red; surplusCount > 0: yellow; Canceled: grey/muted. Match severity tag — 100 success, ≥70 warn, >0 danger, 0 secondary.

**Report:** The session-info header shows the scan **scope** (category name and/or gold karat joined by `·`, or "All Store") next to the store. Six summary cards (StockAt, Found, Missing, Surplus, StateChanged, Match%) — the TagsScanned card is retained but hidden (kept commented as the would-be first card in `inventory-scan-report`); Found/Missing/Surplus/StateChanged are clickable and switch the product-table source. For closed scans each card shows the card total and, stacked below it, **two embedded breakdowns** (`inventory-summary-card`): a **purity breakdown** (Gold/Silver groups, per-karat count + gross weight; zero-value purities hidden) and a **category breakdown** (per snapshot category by frozen `categoryName`, count + gross weight; zero-value categories hidden). The Match% card shows per-karat and per-category match percentages instead. Both breakdowns come from a **single** runtime aggregation in `GetInventoryScanReportQuery` — one `Database.SqlQuery<ScanBreakdownRow>` grouped at the finest grain (`GROUP BY MetalType, Purity, CategoryId`) that is rolled up in memory into `PurityBreakdownDto` (by metal/purity) and `CategoryBreakdownDto` (by category, `CategoryName` frozen off the snapshot). Because every bucket is a SUM, the two rollups are exact partitions of the same base and can never disagree, and the snapshot is scanned once rather than once per dimension. No migration needed for the data; works retroactively for all historical scans and identically for QR and RFID. The Surplus tab additionally exposes **Current Store** + **Current State** columns and matching p-select filters — both reflect the live product at scan-close, so a surplus row may legitimately appear with `State = Sold` or in a different store than the one being counted. Clicking a row opens the product detail drawer by `ShortCode`.

### i18n Keys

Backend: [`src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json`](../src/backend/Api/Resources/Localization/)
Frontend: [`src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`](../src/angular/public/assets/i18n/)

---

## 2. QR Scan (New, Web-Based, Multi-User)

### 2.1 Lifecycle

- **Open**: Created by `StartQrScanCommand(storeId, categoryId?, purity?, notes?)`. One open QR scan
  per (TenantId, StoreId) — enforced by SQL Server filtered unique index
  `WHERE [Status] = 1 AND [ScanType] = 2`. `categoryId` and `purity` are **independent optional scope
  narrows** (both may be set → intersection): when null the whole store / all karats are counted
  (default), when set only that category's / that gold karat's active products enter the opening Stock
  snapshot (the `INSERT...SELECT` gains `AND (@categoryId IS NULL OR p.CategoryId = @categoryId)` and
  `AND (@purity IS NULL OR p.Purity = @purity)`). The chosen category is frozen onto the scan header as
  `CategoryId` + `CategoryName` (denormalized like `StoreName`, surviving category rename/delete); the
  chosen karat is frozen as `Purity` (a static enum — no display string needed). A missing category id
  returns `InventoryStock.Start.CategoryNotFound`; `purity` is gold-only, enforced by the validator
  (`Validation.Purity.NotGold`). **RFID supports the same scopes** via the optional `@CategoryId` /
  `@Purity` on `RFID_GetProductSnapshot` (selected on the device from `RFID_GetCategories` /
  `RFID_GetGoldKarats`); when the device omits them the scan covers the whole store / all karats and
  `CategoryId`/`CategoryName`/`Purity` stay null.
- **Open**: Other users can join via `JoinQrScanCommand(scanId)` (idempotent).
  Anyone can join.
- **Open**: Users scan products via `RegisterQrScanItemCommand(scanId, code, codeType)`
  where `codeType` is `QrScanCodeType.ShortCode` (hardware QR scanner URL segment) or
  `QrScanCodeType.ProductCode` (manual entry from the physical label's printed code).
  Each scan writes an `InventoryStockDetail` row immediately (ProductId set, Epc empty,
  CreatedBy = scanning user).
- **Open**: Users can leave anytime by navigating away — no leave command.
- **Closed**: `FinalizeQrScanCommand(scanId)` — TenantAdmin OR scan owner only.
  Captures StateAtClose for every Stock snapshot, computes Found/Missing/Surplus/
  StateChanged buckets, writes counts, materialises Surplus snapshots, sets
  `Status=Closed, ClosedAt=now`.
- **Canceled**: `CancelQrScanCommand(scanId)` — TenantAdmin OR owner.
  Sets `Status=Canceled, AutoCanceled=false, CanceledReason=ManualUserAction`.
  No calculation. Scan details (`InventoryStockDetail`) remain for audit.
- **Auto-cancel**: `QrScanAutoCancelService` background service runs every 5 minutes.
  Open QR scans with `Created < UtcNow - 1h` are set to
  `Status=Canceled, AutoCanceled=true, CanceledReason=Timeout`. No calculation.

### 2.2 Participants

`InventoryStockParticipant` (composite PK: scanId, userId):

- `JoinedAt`, `LastScanAt`, `ScansCount` (denormalised per-user count)
- `TenantId` of its own, held to the scan by the pair `(TenantId, InventoryStockId)`, as `InventoryStockDetail` and `InventoryStockProductSnapshot` are: a row under another tenant's scan, or under none, is refused by the database.

Both scan types write participant rows:

- **RFID**: `RFID_GetProductSnapshot` inserts one participant row (the scan operator) at scan-open time with `ScansCount = 0`. `RFID_InsInventoryStock` back-fills `ScansCount = TagsScanned` and `LastScanAt` at scan-close. For RFID, `ScansCount` equals the total physical RFID tags read during the session (not a per-item count).
- **QR**: `RegisterQrScanItemCommand` upserts the participant on first scan, then increments `ScansCount` on each subsequent item. `ScansCount` here is the number of individual QR codes scanned by that user.

### 2.3 Business Rules

| Rule                                                                                     | Enforcement                                                                                                                                                                                                                                                                                            |
| ---------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| A product can be scanned **at most once** per QR session — by the first user to scan it. | DB unique index on `(InventoryStockId, ProductId)` prevents duplicate rows. `RegisterQrScanItemCommand` checks with `AnyAsync` before inserting; a duplicate fires the SSE event with `isDuplicate: true` so the scanner gets immediate feedback, but no second `InventoryStockDetail` row is created. |
| A store can only have **one open QR scan** at a time.                                    | `StartQrScanCommand` validates via `AnyAsync` on `(TenantId, StoreId, Status=Open, ScanType=QrCode)`; returns `StoreHasActiveQrScan` error if one already exists.                                                                                                                                      |
| Only the scan owner or a TenantAdmin can **finalize or cancel** a scan.                  | `FinalizeQrScanCommand` and `CancelQrScanCommand` compare `CreatedBy` against `ICurrentUser.Id`; non-owners who are not TenantAdmin get a `Forbidden` error.                                                                                                                                           |
| A StockOfficer **starts and reads counts of their own store only**.                      | `InventoryScanAccess` (`InventoryStocks/Common`): the scan list narrows to the officer's store before the request's `StoreId` filter, `GetInventoryScanReport` and `GetInventoryScanProducts` answer another store's scan id as `InventoryStock.Get.NotFound`, and `StartQrScanCommand` refuses another store with `InventoryStock.Start.StoreForbidden`. The tenant filter does not narrow to a store. |

### 2.4 API Surface

All QR endpoints require authentication. Write operations enforce TenantAdmin-or-owner
authorization inside the command handler; route-level policy is the baseline "any
authenticated user" check.

| Method | Path                                   | Auth                      | Notes                                                                                                                            |
| ------ | -------------------------------------- | ------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| GET    | `api/inventorystocks/qr/{id}/events`   | Any authenticated         | **SSE stream** — pushes `initial-state`, `scan-item`, and `status-changed` events; browser `EventSource` auto-reconnects on drop |
| POST   | `api/inventorystocks/qr/start`         | Any authenticated         | Start new scan → returns new scan `id`; body `{ storeId, categoryId?, notes? }` — `categoryId` narrows scope to one category, omit for whole store |
| POST   | `api/inventorystocks/qr/{id}/join`     | Any authenticated         | Idempotent join; auto-join also happens on first `items` call                                                                    |
| POST   | `api/inventorystocks/qr/{id}/items`    | Any authenticated         | Register one scanned item; body `{ code, codeType }` where `codeType` is `ShortCode` or `ProductCode`                            |
| POST   | `api/inventorystocks/qr/{id}/finalize` | TenantAdmin or scan owner | Close + compute all buckets                                                                                                      |
| POST   | `api/inventorystocks/qr/{id}/cancel`   | TenantAdmin or scan owner | Cancel without computing                                                                                                         |

### 2.5 Frontend Lifecycle

**Discovery (inventory-list):**
Open QR scans appear as normal rows in the inventory list with a green "Açık" status
badge. The list does **not** auto-refresh; users use the "Yenile" button to see new
scans. There is no dedicated active-scan banner — it was removed in favour of the
report-page approach below.

**Joining (inventory-scan-report):**
When a user opens the scan-report page (`/inventory/:id`) for a scan whose
`status = Open` and `scanType = QrCode`, a call-to-action panel is rendered at the
top of the page:

- **"Sayıma Katıl"** button (primary) — navigates to `/inventory/qr-scan/:id`.
- **"İptal Et"** button (danger, outlined) — visible only to TenantAdmin or the scan
  owner; opens a confirm dialog, calls `CancelQrScan`, then navigates to `/inventory`.

**Active scan screen (`/inventory/qr-scan/:id`):**

- SSE stream opened via `EventSource(/api/inventorystocks/qr/{id}/events, { withCredentials: true })`.
  Browser auto-reconnects on disconnect. Stream closed on component destroy (`ngOnDestroy`).
- **Scanning** — one `injectScanner({ intercept: true, … })` (`@core/scanning`) covers both the
  hardware reader and the camera; the screen never sees which produced a code. Sends
  `codeType = ShortCode` (a QR label carries the full product URL, and the scanner extracts the
  path segment). Its `enabled` is `!stopped() && !manualEntryVisible()`, which is the whole of the
  pause handling — closed sessions and the manual-entry dialog both take the reader off the screen
  with no imperative pause/resume.
- **Manual entry**: "Manuel Giriş" opens a `p-dialog` where the user types the physical label's
  `ProductCode`; submits with Enter or "Onayla". It goes through `scanner.submit()` like everything
  else, which queues it behind any scan still in flight and reports the code as `'typed'` — that is
  what selects `codeType = ProductCode` instead of the reader's `ShortCode`.
- Shows progress bar (`ScannedUniqueProducts / TotalProducts`) with a **scope tag** beside the
  progress label (`liveData()?.categoryName` or the "All Store" label) — `TotalProducts` comes from `QrScanLiveDto.TotalProducts` in the SSE `initial-state` event (`liveData()?.totalProducts`), **not** from `stockAtCount` on the REST DTO (which is always `0` for QR scans). For a category-scoped scan `TotalProducts` is only that category's active product count. The `progressPercent` computed and the progress label template both fall back to `r.stockAtCount` only for closed/historical scans when no SSE connection is active. Live participants
  panel, and a recent-items feed (prepended from `scan-item` SSE events).
- **In-scope progress.** `ScannedUniqueProducts` counts only products that are in this scan's Stock
  baseline (the baseline was built with the scope filter — store + optional category — so it *is* the
  scope). An **out-of-scope read** — a product from a different store, or a different category in a
  category-scoped scan — is still recorded server-side (it materialises as **Surplus** at finalize) but
  carries `isSurplus: true` on its `scan-item` event so it does **not** advance the progress bar. This
  keeps `ScannedUniqueProducts ≤ TotalProducts` always; without it a category scan inflated past 100%
  whenever an out-of-category item was read. Out-of-scope items appear in the feed with a distinct
  "Out of scope" tag (`inventory.scan.qr.outOfScopeTag`) and row styling.
- "Bitir" button (finalize) and "İptal Et" button visible only to TenantAdmin or
  scan owner.
- Other participants see only a "Geri Dön" navigation link.
- When `status-changed` SSE event arrives, the stream is closed and the user is automatically
  navigated after a 3-second delay:
  - `Closed` → `/inventory/:id` (report page)
  - `Canceled` → `/inventory` (list)

**Starting a new scan (`/inventory/qr-scan-start`):**

- Store selector + optional **category selector** (`lookupData.categories()`, clearable — empty =
  whole store) → `StartQrScan` command → on success navigate to `/inventory/qr-scan/:newId`.
- `StoreHasActiveQrScan` error is surfaced as a toast.

### 2.6 Real-time Mechanism: SSE (Server-Sent Events)

The scan screen uses .NET 10 native `TypedResults.ServerSentEvents` and the browser's
`EventSource` API. No polling, no SignalR, no WebSockets — pure HTTP/1.1 streaming.

#### Server architecture

`IQrScanEventBus` (singleton) — `Dictionary<int, List<Channel<QrScanBusEvent>>>` keyed by scan ID.

Each `EventSource` connection subscribes a new `Channel` reader:

1. `Subscribe(scanId)` is called **before** the initial-state query to avoid a race condition
   (an event between the subscribe and the query would otherwise be lost).
2. The SSE iterator yields `initial-state` (full `QrScanLiveDto` JSON), then streams
   `scan-item` and `status-changed` events as they arrive via the `Channel`.
3. `Close(scanId)` calls `Writer.TryComplete()` on all subscriber channels for that scan —
   `ReadAllAsync` terminates cleanly, ending the SSE response.

#### SSE event types

| Event type       | Data shape                             | Trigger                                               |
| ---------------- | -------------------------------------- | ----------------------------------------------------- |
| `initial-state`  | Full `QrScanLiveDto` JSON              | On first connect — gives the client the current state |
| `scan-item`      | `QrScanItemDto` (incl. `isDuplicate` + `isSurplus`) | After each successful `RegisterQrScanItemCommand` |
| `status-changed` | `{ "status": "Closed" \| "Canceled" }` | After finalize, cancel, or auto-cancel timeout        |

**`QrScanLiveDto` fields (initial-state payload):**

| Field                  | Type                      | Description                                                                               |
| ---------------------- | ------------------------- | ----------------------------------------------------------------------------------------- |
| `storeName`            | `string`                  | Display name of the scanned store                                                         |
| `categoryName`         | `string?`                 | Scan scope — category name when the scan is narrowed to one category, `null` = whole store |
| `createdBy`            | `int?`                    | UserId of the scan creator                                                                |
| `status`               | `InventoryStockStatus?`   | Current scan status (`Open`, `Closed`, `Canceled`)                                        |
| `totalProducts`        | `int`                     | Active products in the store at scan-open (Stock-kind snapshot rows). This is the denominator for QR progress — **`StockAtCount` on the REST DTO is always `0` for QR scans.** |
| `scannedUniqueProducts`| `int`                     | Distinct **in-scope** products scanned so far — only those present in the Stock baseline. Out-of-scope reads (`isSurplus`) are excluded, so this never exceeds `totalProducts`. |
| `participants`         | `ParticipantSummaryDto[]` | Each active participant with `displayName`, `isDeleted`, `scansCount` and `lastScanAt`    |
| `recentItems`          | `QrScanItemDto[]`         | Last N scanned items (most recent first), each with `scannedByUserName` + `scannedByUserIsDeleted` |

#### Client counter updates (no round-trip)

On `scan-item`:

- `totalScans++` always
- `scannedUniqueProducts++` only if `!isDuplicate && !isSurplus` — duplicates are already counted, and
  out-of-scope (surplus) reads are not part of the counted scope, so neither advances progress.

This eliminates any DB round-trip for counter refresh. Server-side, `RegisterQrScanItemCommand`
resolves `isDuplicate` and `isSurplus` in a single round-trip (two EXISTS sub-queries keyed on
`(InventoryStockId, ProductId)` — the Details unique index and the snapshot PK), so the scope feature
adds **no extra query** to the hot scan path. `GetQrScanLiveQuery` computes the same in-scope count for
the `initial-state` payload so a reconnect agrees with the live counters.

#### `QrScanCodeType` discriminator

| Value         | When used                                               | Lookup path                        |
| ------------- | ------------------------------------------------------- | ---------------------------------- |
| `ShortCode`   | Hardware QR scanner or camera — encodes the product URL | `Products WHERE ShortCode = @code` |
| `ProductCode` | Manual entry dialog — typed from the physical label     | `Products WHERE Code = @code`      |

The frontend always sends the type explicitly — no server-side heuristic detection.

#### Inventory list

**No auto-refresh** — manual refresh via "Yenile" button (unchanged).

> For multi-server (load balancer) considerations and the Redis Pub/Sub migration path,
> see [SSE-SCALING.md](../platform/SSE-SCALING.md).

### 2.7 StateChanged in QR Scans

`FinalizeQrScanCommand` applies the same StateChanged restoration as RFID:

- Capture `StateAtClose` for each Stock snapshot.
- Exclude state-changed rows from Found/Missing.
- StateChanged is its own count + weight total.
- Soft-deleted products are treated as Archived (StateChanged).
