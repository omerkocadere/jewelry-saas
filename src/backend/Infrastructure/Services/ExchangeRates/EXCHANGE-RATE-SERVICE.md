# Exchange Rate Service — Reference Guide

> **Scope:** This document describes the current architecture and behavior of the `ExchangeRateService` and all related types. It is a living reference — keep it in sync with the code.

---

## Table of Contents

- [Overview](#overview)
- [Architecture](#architecture)
- [Domain Model](#domain-model)
- [Configuration](#configuration)
- [Caching Strategy](#caching-strategy)
- [Snapshot Loading](#snapshot-loading)
- [Anomaly Detection](#anomaly-detection)
- [Provider Status Evaluation](#provider-status-evaluation)
- [Operational Validity (Harem-First Logic)](#operational-validity-harem-first-logic)
- [Public API](#public-api)
  - [Metal Rates (Product Pricing)](#metal-rates-product-pricing)
  - [Conversion Rates (FixedCost Products)](#conversion-rates-fixedcost-products)
  - [Rate Status (Health Dashboard)](#rate-status-health-dashboard)
- [Product Pricing Integration](#product-pricing-integration)
- [Status Endpoint & DTOs](#status-endpoint--dtos)
- [Database Schema & Indexes](#database-schema--indexes)
- [DB Query Budget](#db-query-budget)
- [Operational Scenarios](#operational-scenarios)
- [Source Files](#source-files)
- [Future Considerations](#future-considerations)

---

## Overview

`ExchangeRateService` is the **single source of truth** for all exchange rate validation and display logic in KuyumSmart.

**Design goals:**

- One DB query per cache window (shared across all requests via `HybridCache`)
- Per-request in-memory snapshot via `FrozenDictionary` — zero allocations after first access
- In-memory anomaly detection against a configurable rolling-average baseline
- Harem-first: Altinkaynak is opt-in fallback, never a veto
- No cross-provider comparison — Harem self-consistency is the only quality gate

**Dependencies:** `IApplicationDbContext`, `TimeProvider`, `ILogger<ExchangeRateService>`, `IOptionsSnapshot<ExchangeRateOptions>`, `HybridCache`

**Lifetime:** Scoped (tied to `DbContext`). `HybridCache` is singleton — shared across all scopes.

---

## Architecture

```
                        ┌──────────────────────────────────┐
                        │         HTTP Request              │
                        └──────────┬───────────────────────┘
                                   │
                    ┌──────────────▼──────────────┐
                    │   GetOrLoadSnapshotAsync()   │
                    │                              │
                    │  1. _snapshot field (L1)     │ ← per-request FrozenDictionary
                    │     hit? return immediately  │
                    │                              │
                    │  2. HybridCache (L2)         │ ← process-wide, SnapshotCacheTtlSeconds TTL
                    │     hit? freeze + return     │
                    │                              │
                    │  3. BuildSnapshotAsync()     │ ← cache miss: single FromSql query
                    │     ROW_NUMBER() OVER        │
                    │     (PARTITION BY Provider,  │
                    │      CurrencyCode            │
                    │      ORDER BY QueryDate DESC,│
                    │      Id DESC)                │
                    │     WHERE QueryDate >= cutoff│ ← now - AnomalyWindowMinutes
                    │     WHERE _rn <= N           │ ← SnapshotRowsPerPair (default: 10)
                    └──────────────┬───────────────┘
                                   │
        ┌──────────────────────────┼──────────────────────────┐
        │                          │                          │
        ▼                          ▼                          ▼
  GetMetalRatesAsync     GetConversionRatesAsync      GetRateStatusAsync
  (product pricing)      (FixedCost conversion)       (health dashboard)
        │                          │                          │
        └─── GetPreferredRateAsync ┘                          │
                    │                                         │
                    ▼                                         ▼
          EvaluateProviderStatus              DetermineOperationalValidity
          (Missing/Anomalous/Valid)           (Harem-first fallback logic)
```

All three public methods share the same snapshot — at most one DB query per cache window.

---

## Domain Model

### `ExchangeRate` Entity

Inherits from `BaseEntity<int>` (Id only, no audit fields).

| Property       | Type             | Description                                  |
| -------------- | ---------------- | -------------------------------------------- |
| `Provider`     | `Provider`       | Data source (`Harem` = 1, `Altinkaynak` = 2) |
| `CurrencyCode` | `CurrencyCode`   | Currency pair (e.g. `HAS_ALTIN`, `USD_TRY`)  |
| `BuyingPrice`  | `decimal(18,3)`  | Bid price — used for precious metal rates    |
| `SellingPrice` | `decimal(18,3)`  | Ask price — used for fiat conversion rates   |
| `RateDate`     | `DateTimeOffset` | When the rate was effective at the source    |
| `QueryDate`    | `DateTimeOffset` | When the rate was fetched/stored             |

### Enums

**`Provider`** — `None` (0, invalid), `Harem` (1), `Altinkaynak` (2)

**`CurrencyCode`** — pairs and metals (full list, mapping and provenance:
`docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md`):

| Code            | Description                              |
| --------------- | ----------------------------------------- |
| `HAS_ALTIN`     | Has altın (fine gold) gram rate in TRY    |
| `HAS_USD`       | Has altın gram rate in US Dollar          |
| `HAS_EUR`       | Has altın gram rate in Euro               |
| `GUMUS_TL`      | Silver gram rate in Turkish Lira          |
| `XAG_USD`       | Silver gram rate in US Dollar             |
| `XAG_EUR`       | Silver gram rate in Euro                  |
| `USD_TRY`       | US Dollar to Turkish Lira                 |
| `EUR_TRY`       | Euro to Turkish Lira                      |
| `EUR_USD`       | Euro to US Dollar                         |
| `GRAM_ALTIN`    | Stamped bar (24K), gram rate in TRY       |
| `GRAM_USD`      | Stamped bar (24K), gram rate in US Dollar |
| `GRAM_EUR`      | Stamped bar (24K), gram rate in Euro      |
| `AYAR_22`       | Stamped bar, 22K — gram rate in TRY       |
| `AYAR_14`       | Stamped bar, 14K — gram rate in TRY       |

Plus twelve minted-coin codes (`CEYREK_ESKI`…`ATA5_YENI`), priced per piece rather than per gram —
see `docs/pos/VALUABLES-AND-VALUATION.md`.

`CurrencyCode` is stored as a **string** in the database (via `HasConversion<string>()`) for readability. `Provider` is stored as **int**.

**`DisplayCurrency`** — `None` (0, sentinel for GramBased), `TRY` (1), `USD` (2), `EUR` (3)

**`MetalType`** — `Gold` (0), `Silver` (1)

---

## Configuration

### `ExchangeRateOptions`

Bound from `appsettings.json` section `"ExchangeRate"`. Validated with `[Range]` data annotations at startup via `ValidateOnStart()`.

Options are read via `IOptionsSnapshot<ExchangeRateOptions>`, which provides updated values **per scope** — config changes in `appsettings.json` take effect on the next HTTP request without a restart. `ValidateDataAnnotations()` runs on every options access (not just startup), so invalid runtime changes are caught immediately on the next request as an `OptionsValidationException`. `ValidateOnStart()` additionally forces a validation check at startup to fail fast.

```json
{
  "ExchangeRate": {
    "MaxDeviationPercentage": 5,
    "AnomalyWindowMinutes": 14400,
    "UseFallbackProvider": true
  }
}
```

| Property                  | Type   | Default | Range   | Description                                                                                                                                                                                                                    |
| ------------------------- | ------ | ------- | ------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `MaxDeviationPercentage`  | `int`  | 5       | 1–100   | % deviation from the anomaly baseline that triggers `Anomalous` status.                                                                                                                                                        |
| `AnomalyWindowMinutes`    | `int`  | 5       | 1–43200 | DB query window size. Only rows with `QueryDate >= now - window` are loaded. Capped at 43200 (30 days) to prevent `DateTimeOffset` overflow. **Note:** POCO default is 5, but `appsettings.json` configures `14400` (10 days). |
| `SnapshotRowsPerPair`     | `int`  | 10      | 2–100   | Max rows per `(Provider, CurrencyCode)` pair in the snapshot. Row 1 = latest rate, rows 2–N = anomaly baseline. Higher values improve baseline stability.                                                                      |
| `SnapshotCacheTtlSeconds` | `int`  | 5       | 1–300   | `HybridCache` TTL. All HTTP requests within this window share one DB query. 5 s means at most one missed Altinkaynak update per window.                                                                                        |
| `UseFallbackProvider`     | `bool` | true    | —       | Allow Altinkaynak as fallback when Harem is not `Valid`. When `false`, the system returns an error if Harem is unavailable.                                                                                                    |

---

## Caching Strategy

Two-layer caching eliminates redundant DB work:

| Layer          | Backing           | Scope                | TTL                       | Key                        |
| -------------- | ----------------- | -------------------- | ------------------------- | -------------------------- |
| **L1** (field) | `_snapshot` field | Per-request (Scoped) | Lifetime of the DI scope  | N/A (single field)         |
| **L2** (cache) | `HybridCache`     | Process-wide         | `SnapshotCacheTtlSeconds` | `"exchange-rate-snapshot"` |

**Flow:**

1. Check `_snapshot` — if populated, return immediately (zero-cost repeat calls within a request).
2. Call `HybridCache.GetOrCreateAsync()` — if cached, deserialize and freeze into `FrozenDictionary`.
3. On cache miss, `BuildSnapshotAsync()` executes the SQL query. `HybridCache` prevents stampedes — only one factory runs on concurrent misses.

**Serialization note:** `HybridCache` serializes via System.Text.Json. `FrozenDictionary` cannot be deserialized (read-only, no `Add()`). The factory returns a mutable `Dictionary<string, RateSnapshot>`, which is converted to `FrozenDictionary` after retrieval. Snapshot keys are encoded as `"{(int)provider}_{(int)code}"` because `ValueTuple` keys are not supported as JSON property names.

---

## Snapshot Loading

`BuildSnapshotAsync()` executes a single parameterized raw SQL query via EF Core `FromSql`:

```sql
SELECT [Id], [Provider], [CurrencyCode], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate]
FROM (
    SELECT [Id], [Provider], [CurrencyCode], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate],
        ROW_NUMBER() OVER (
            PARTITION BY [Provider], [CurrencyCode]
            ORDER BY [QueryDate] DESC, [Id] DESC
        ) AS [_rn]
    FROM [ExchangeRates]
    WHERE [QueryDate] >= @cutoff
) AS [ranked]
WHERE [_rn] <= @n
```

- **Why raw SQL:** EF Core cannot translate `GroupBy().SelectMany(g => g.Take(N))` (top-N-per-group) to SQL. `ROW_NUMBER() OVER (PARTITION BY ...)` is the correct SQL Server pattern.
- **`@cutoff`** = `now - AnomalyWindowMinutes` — bounds the scan to recent data.
- **`@n`** = `SnapshotRowsPerPair` — limits rows per partition.
- Parameters are interpolated as `DbParameter`s by `FromSql`'s `FormattableString` handling — no SQL injection risk.

After loading, rows are grouped by `(Provider, CurrencyCode)` and projected into:

```csharp
private sealed record RateSnapshot(ExchangeRate Latest, decimal? AnomalyBaseline);
```

- **`Latest`** — row with max `(QueryDate, Id)` per group (deterministic tie-breaking).
- **`AnomalyBaseline`** — average `BuyingPrice` of all other rows with `BuyingPrice > 0`; `null` when only one row exists.

---

## Anomaly Detection

Per `(Provider, CurrencyCode)` pair, the baseline is computed from the snapshot:

```csharp
var baseline = g
    .Where(r => r.Id != latest.Id && r.BuyingPrice > 0)
    .Average(r => (decimal?)r.BuyingPrice);
```

- Excludes exactly the latest row by `Id` (not by date — rows sharing the same `QueryDate` as `Latest` still contribute to the baseline).
- Excludes rows with `BuyingPrice <= 0` (treated as data errors).
- Returns `null` when only one row exists in the window.

**Deviation calculation:**

$$\text{deviation} = \frac{|\text{price} - \text{baseline}|}{\text{baseline}} \times 100$$

Rounded to 1 decimal place. Compared against `MaxDeviationPercentage`.

---

## Provider Status Evaluation

`EvaluateProviderStatus(rate, anomalyBaseline)` returns one of three states:

| Status      | Condition                                                                                   | Usable? |
| ----------- | ------------------------------------------------------------------------------------------- | ------- |
| `Missing`   | `rate` is `null` (no data within `AnomalyWindowMinutes`)                                    | No      |
| `Anomalous` | `rate.BuyingPrice <= 0` OR `rate.SellingPrice <= 0` OR deviation > `MaxDeviationPercentage` | No      |
| `Valid`     | Positive prices and within deviation tolerance (or no baseline — deviation check skipped)   | Yes     |

**Evaluation order:** Missing → Anomalous (zero/negative price) → Anomalous (deviation) → Valid.

> **Cold start / gap-resume:** When only one row exists in the snapshot window, `AnomalyBaseline` is `null` and the deviation check is skipped entirely. The rate is accepted as `Valid` if prices are positive. This is intentional — requiring a baseline at startup would deadlock the system. The zero-price guard still applies.

**Freshness guarantee:** The SQL `WHERE [QueryDate] >= {cutoff}` ensures every snapshot row is within the anomaly window at build time. No secondary clock re-check in `EvaluateProviderStatus` — a redundant check would cause false `Missing` responses when a cached snapshot holds a near-expiry row while newer data already exists in the DB.

---

## Operational Validity (Harem-First Logic)

`DetermineOperationalValidity()` returns a `ValidationDecision`:

```csharp
private sealed record ValidationDecision(
    bool IsValid,
    decimal? Price,
    Provider PreferredProvider,
    bool FallbackMode,
    string? RejectionReason
);
```

**Decision tree:**

```
Harem Valid?
  ├── YES → Price = Harem.BuyingPrice, Provider = Harem, FallbackMode = false
  └── NO  → Altinkaynak Valid AND UseFallbackProvider?
              ├── YES → LogWarning + Price = Altinkaynak.BuyingPrice, FallbackMode = true
              └── NO  → GenerateRejectionReason → IsValid = false
```

The `LogError` for invalid rates is emitted once by `GetRateStatusAsync`, after `DetermineOperationalValidity` returns — never inside `DetermineOperationalValidity` itself. `EvaluateProviderStatus` emits `LogWarning` when anomaly deviation is detected.

**Rejection reasons** (Turkish, for operator dashboards):

| Condition                          | Message                                          |
| ---------------------------------- | ------------------------------------------------ |
| Both providers missing             | `"Her iki kaynaktan da veri alınamıyor"`         |
| Harem missing, fallback disabled   | `"Harem veri göndermiyor, fallback kapalı"`      |
| Harem anomalous, fallback disabled | `"Harem anomali tespit edildi, fallback kapalı"` |
| Both providers anomalous           | `"Her iki kaynak da anomali gösteriyor"`         |
| Other combinations                 | `"Harem {status}, Altinkaynak {status}"`         |

---

## Public API

### Interface: `IExchangeRateService`

Defined in `Application/Common/Interfaces/Services/IExchangeRateService.cs`.

#### Metal Rates (Product Pricing)

```csharp
Task<MetalRatesResult> GetMetalRatesAsync(DisplayCurrency currency, CancellationToken ct);
```

Returns validated gold and silver gram rates **directly in the requested currency** — no intermediate TRY conversion.

**`MetalRate` record** (non-nullable fields — unavailability signalled by the outer `?`):

```csharp
public sealed record MetalRate(decimal Price, Provider Source);
public sealed record MetalRatesResult(MetalRate? Gold, MetalRate? Silver);
```

**Metal rate mapping** (`MapToMetalCurrencyCode`):

| MetalType | DisplayCurrency | CurrencyCode | Price field used |
| --------- | --------------- | ------------ | ---------------- |
| Gold      | TRY             | `HAS_ALTIN`  | `BuyingPrice`    |
| Gold      | USD             | `HAS_USD`    | `BuyingPrice`    |
| Gold      | EUR             | `HAS_EUR`    | `BuyingPrice`    |
| Silver    | TRY             | `GUMUS_TL`   | `BuyingPrice`    |
| Silver    | USD             | `XAG_USD`    | `BuyingPrice`    |
| Silver    | EUR             | `XAG_EUR`    | `BuyingPrice`    |

#### Conversion Rates (FixedCost Products)

```csharp
Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
    DisplayCurrency target, CancellationToken ct);
```

Returns multipliers: `sourcePrice × multiplier = targetPrice`. Self-conversion returns `1.0m`.

Fiat cross-rates use `SellingPrice` (ask). Direction is resolved by `ResolveCrossPair`:

| From → To | DB Pair   | Direction | Price used         |
| --------- | --------- | --------- | ------------------ |
| USD → TRY | `USD_TRY` | multiply  | `SellingPrice`     |
| TRY → USD | `USD_TRY` | invert    | `1 / SellingPrice` |
| EUR → TRY | `EUR_TRY` | multiply  | `SellingPrice`     |
| TRY → EUR | `EUR_TRY` | invert    | `1 / SellingPrice` |
| EUR → USD | `EUR_USD` | multiply  | `SellingPrice`     |
| USD → EUR | `EUR_USD` | invert    | `1 / SellingPrice` |

#### Rate Status (Health Dashboard)

```csharp
Task<Result<RateItem>> GetRateStatusAsync(CurrencyCode currencyCode, CancellationToken ct);
```

Always returns `Result.Success` — check `RateItem.Price` for business-level validity (`null` = unavailable). Reuses the same snapshot as the pricing methods.

---

## Product Pricing Integration

Query handlers (`GetProducts`, `GetProductById`, `GetProductByShortCode`) build a `PriceCalculationContext` once per query:

```csharp
public sealed record PriceCalculationContext(
    MetalRatesResult Metals,
    DisplayCurrency DisplayCurrency,
    IReadOnlyDictionary<DisplayCurrency, decimal?> ConversionRates
);
```

**`ProductEnrichment.CalculatePrice`:**

- **GramBased:**
  $$\text{Price} = (\text{Workmanship} + \text{KaratFineness}) \times \text{NetWeight} \times \text{MetalRate} \times (1 + \frac{\text{ProfitMargin}}{100})$$
  `MetalRate` = `ctx.Gold.Price` or `ctx.Silver.Price` — already in the tenant's display currency.

- **FixedCost:**
  $$\text{Price} = \text{Cost} \times \text{ConversionRate}[\text{sourceCurrency}] \times (1 + \frac{\text{ProfitMargin}}{100})$$

Returns `(0, DisplayCurrency)` when required rates are unavailable. Final price is rounded to 2 decimal places.

**`ProductEnrichment.EnrichMetalRateDisplay`:**

Sets `dto.MetalRateDisplay` (rounded to 3 decimals) and `dto.MetalRateProvider` (`"Harem"` / `"AK"`). No-op for FixedCost products.

**Data flow:**

```
ExchangeRateService
  ├── GetMetalRatesAsync(displayCurrency) → MetalRatesResult(Gold?, Silver?)
  └── GetConversionRatesAsync(displayCurrency) → { TRY: x, USD: y, EUR: z }
                    │
                    ▼
          PriceCalculationContext
                    │
        ┌───────────┼───────────┐
        ▼           ▼           ▼
  CalculatePrice  EnrichMetal  EnrichDetail
  (per product)   RateDisplay  Images
```

---

## Status Endpoint & DTOs

### Endpoint

`GET /api/ExchangeRates/status` — requires authentication (any role). Returns `ExchangeRateStatusDto`.

> The route uses the class name `ExchangeRates` as-is (no `GroupName` override).

### `ExchangeRateStatusDto`

```csharp
public record ExchangeRateStatusDto
{
    public required HealthStatus Status { get; init; } // Healthy / Degraded / Unhealthy
    public required DateTimeOffset Timestamp { get; init; }
    public required RateItem Gold { get; init; }       // Pair = "XAU/{displayCurrency}"
    public required RateItem Silver { get; init; }     // Pair = "XAG/{displayCurrency}"
    public required RateItem Fiat1 { get; init; }      // First fiat cross-rate
    public required RateItem Fiat2 { get; init; }      // Second fiat cross-rate
    public IReadOnlyList<RateItem> AllRates { get; init; } = []; // SuperAdmin only, all 9 pairs
}
```

**`HealthStatus`** — gold-centric: `Healthy` (Harem gold valid), `Degraded` (gold on fallback), `Unhealthy` (gold unavailable).

### `RateItem`

```csharp
public record RateItem
{
    public string Pair { get; init; } = string.Empty;
    public decimal? Price { get; init; }          // Validated operational price; null = unavailable
    public bool IsFallback { get; init; }         // True when Altinkaynak is serving
    public string? Provider { get; init; }        // "Harem" / "Altinkaynak" / null
    public string? RejectionReason { get; init; } // Turkish explanation; null = OK
    public ProviderInfo Harem { get; init; } = ProviderInfo.Empty;
    public ProviderInfo Altinkaynak { get; init; } = ProviderInfo.Empty;

    public static readonly RateItem Unavailable = new(); // Used in error/catch fallback paths
}
```

Non-SuperAdmin callers receive `ProviderInfo.Empty` for both `Harem` and `Altinkaynak` — diagnostic data is masked.

### `ProviderInfo`

```csharp
public sealed record ProviderInfo(
    ExchangeRate? Rate = null,
    ProviderStatus Status = ProviderStatus.Missing,
    decimal? DeviationPercent = null
)
{
    public static readonly ProviderInfo Empty = new(); // Sentinel for non-SuperAdmin masking
}
```

### Fiat Rate Resolution in Query Handler

The `GetExchangeRateStatusQuery` handler resolves two fiat cross-rates based on the tenant's `DisplayCurrency`:

| Tenant Currency | Fiat1 Pair | Fiat2 Pair |
| --------------- | ---------- | ---------- |
| TRY             | USD/TRY    | EUR/TRY    |
| USD             | TRY/USD    | EUR/USD    |
| EUR             | TRY/EUR    | USD/EUR    |

> **Note:** All fiat rates in the status endpoint use `Invert: false` — the raw DB pair price is returned as-is regardless of the pair label direction. The label format `Counter/Display` is a UI convention; the price always represents the DB pair's natural direction (e.g. `TRY/USD` label still shows the `USD_TRY` rate value, meaning "1 USD = X TRY").

---

## Database Schema & Indexes

`ExchangeRateConfiguration` defines two indexes optimized for the snapshot query:

**1. Standalone QueryDate index** — for the `WHERE [QueryDate] >= {cutoff}` filter:

```
IX_ExchangeRates_QueryDate
  Key: QueryDate
  Include: Provider, CurrencyCode, BuyingPrice, SellingPrice
```

Allows SQL Server to seek directly to the cutoff boundary. Covers most of the SELECT list; `Id` is implicitly available (clustered key) but `RateDate` requires a key lookup.

**2. Composite covering index** — for the `ROW_NUMBER() OVER (PARTITION BY Provider, CurrencyCode ORDER BY QueryDate DESC)`:

```
IX_ExchangeRates_Provider_CurrencyCode_QueryDate
  Key: Provider, CurrencyCode, QueryDate
  Include: BuyingPrice, SellingPrice
```

Column order matches `PARTITION BY` + `ORDER BY` so SQL Server uses an index seek with row-goal early termination (top-N-per-partition without a full table scan). Like the standalone index, `RateDate` is not included — a key lookup is needed for that column.

---

## DB Query Budget

| Path                          | DB Queries | Notes                                           |
| ----------------------------- | ---------- | ----------------------------------------------- |
| Product list / product detail | 0 or 1     | 0 if `HybridCache` hit; 1 on cache miss         |
| Health dashboard              | 0 or 1     | Reuses snapshot; 0 if pricing already loaded it |
| Both paths in same request    | 0 or 1     | Snapshot is shared across all methods           |

**Max rows per cache miss:** `SnapshotRowsPerPair × numPairs × numProviders` = 10 × 9 × 2 = **180 rows** (at default settings; actual count is lower since not all providers report all pairs).

---

## Operational Scenarios

### Scenario 1: Harem Valid (Normal Operation)

```
Harem:       Valid  (₺3,500 BuyingPrice)
Altinkaynak: Valid  (₺3,510 BuyingPrice)  ← irrelevant

RateItem:
  Price          = 3500
  Provider       = "Harem"
  IsFallback     = false
  RejectionReason = null
```

### Scenario 2: Harem Missing, Altinkaynak Valid, Fallback Enabled

```
Harem:       Missing  (no data within AnomalyWindowMinutes)
Altinkaynak: Valid    (₺3,485 BuyingPrice)
UseFallbackProvider: true

RateItem:
  Price          = 3485
  Provider       = "Altinkaynak"
  IsFallback     = true
  RejectionReason = null
```

### Scenario 3: Harem Anomalous, Fallback Disabled

```
Harem:       Anomalous  (₺4,800 — 37% deviation from baseline)
UseFallbackProvider: false

RateItem:
  Price          = null
  Provider       = null
  IsFallback     = false
  RejectionReason = "Harem anomali tespit edildi, fallback kapalı"
```

### Scenario 4: Both Missing

```
Harem:       Missing
Altinkaynak: Missing

RateItem:
  Price          = null
  Provider       = null
  IsFallback     = false
  RejectionReason = "Her iki kaynaktan da veri alınamıyor"
```

### Scenario 5: Both Anomalous

```
Harem:       Anomalous  (zero BuyingPrice)
Altinkaynak: Anomalous  (42% deviation)

RateItem:
  Price          = null
  Provider       = null
  IsFallback     = false
  RejectionReason = "Her iki kaynak da anomali gösteriyor"
```

### Scenario 6: Cold Start (Single Row)

```
Harem:       1 row in window, BuyingPrice > 0, SellingPrice > 0
             AnomalyBaseline = null (no prior rows to average)

→ Deviation check skipped
→ Status = Valid (zero-price guard passed)
```

---

## Source Files

| File                                                                | Layer          | Role                                                                                  |
| ------------------------------------------------------------------- | -------------- | ------------------------------------------------------------------------------------- |
| `Domain/ExchangeRates/ExchangeRate.cs`                              | Domain         | Entity                                                                                |
| `Domain/ExchangeRates/Provider.cs`                                  | Domain         | `Provider` enum (None, Harem, Altinkaynak)                                            |
| `Domain/ExchangeRates/CurrencyCode.cs`                              | Domain         | `CurrencyCode` enum (9 supported pairs)                                               |
| `Domain/ExchangeRates/ExchangeRateErrors.cs`                        | Domain         | Static error definitions                                                              |
| `Domain/Common/DisplayCurrency.cs`                                  | Domain         | `DisplayCurrency` enum (None, TRY, USD, EUR)                                          |
| `Application/Common/Interfaces/Services/IExchangeRateService.cs`    | Application    | `MetalRate`, `MetalRatesResult` records + interface contract                          |
| `Application/ExchangeRates/GetStatus/GetExchangeRateStatusQuery.cs` | Application    | Query handler for status endpoint                                                     |
| `Application/ExchangeRates/GetStatus/ExchangeRateStatusDto.cs`      | Application    | `ExchangeRateStatusDto`, `RateItem`, `ProviderInfo`, `HealthStatus`, `ProviderStatus` |
| `Application/Products/Common/PriceCalculationContext.cs`            | Application    | Immutable rate snapshot for product enrichment                                        |
| `Application/Products/Common/ProductEnrichment.cs`                  | Application    | Price calculation and metal rate display enrichment                                   |
| `Infrastructure/Services/ExchangeRates/ExchangeRateService.cs`      | Infrastructure | Service implementation (snapshot, caching, anomaly, validation)                       |
| `Infrastructure/Services/ExchangeRates/ExchangeRateOptions.cs`      | Infrastructure | Configuration POCO with `[Range]` bounds                                              |
| `Infrastructure/Data/Configurations/ExchangeRateConfiguration.cs`   | Infrastructure | EF Core entity configuration + index definitions                                      |
| `Api/Endpoints/ExchangeRates.cs`                                    | API            | `GET /api/ExchangeRates/status` endpoint                                              |

---

## Future Considerations

- **Weighted moving average:** The current anomaly baseline uses a simple average of all window rows. A time-weighted or exponentially-weighted moving average would give more influence to recent data points, improving anomaly detection during volatile market periods.
- **Per-currency anomaly thresholds:** `MaxDeviationPercentage` is global. Precious metals (XAU, XAG) are inherently more volatile than fiat pairs (USD/TRY). Per-`CurrencyCode` thresholds could reduce false anomalies on metals while keeping fiat checks tight.
- **Alerting integration:** Anomaly detection currently logs warnings/errors. Integration with an external alerting system (e.g. Application Insights alerts, PagerDuty) would improve incident response time.
- **Additional providers:** The Harem-first / Altinkaynak-fallback model is hardcoded in `DetermineOperationalValidity` and `GetPreferredRateAsync`. Adding a third provider would require refactoring the priority chain — consider a ranked provider list.
- **Distributed cache layer:** `HybridCache` is process-local (L1 in-memory). In a multi-instance deployment, each instance builds its own snapshot independently. Adding a distributed L2 (e.g. Redis via `HybridCache`'s `IDistributedCache` support) would further reduce DB load.
- **Snapshot staleness observability:** The current `SnapshotCacheTtlSeconds` window means data can be up to TTL seconds old. Exposing the snapshot build timestamp in the status response would give operators visibility into cache freshness.
- **`RateSource` enum cleanup:** `Domain/ExchangeRates/RateSource.cs` duplicates the `Provider` enum and is not referenced anywhere in the codebase. It should be removed to avoid confusion.
- **Index coverage for `RateDate`:** Both snapshot indexes omit `RateDate` from their `INCLUDE` columns. The snapshot query SELECTs `RateDate`, causing a key lookup per row. Adding `RateDate` to `IncludeProperties` on either index would make it fully covering and eliminate the lookups — a worthwhile optimization if the `ExchangeRates` table grows large.
