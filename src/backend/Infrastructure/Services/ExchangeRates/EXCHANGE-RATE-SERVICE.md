# Exchange Rate Service Documentation

## Overview

`ExchangeRateService` is the **single source of truth** for all exchange rate validation and display logic in KuyumSmart.

**Design goals:**

- One DB query per HTTP request (request-scoped snapshot)
- In-memory anomaly detection against a configurable rolling-average window
- Harem-first: Altinkaynak is opt-in fallback, never a veto
- No cross-provider comparison — Harem self-consistency is the only quality gate

**Runtime Configuration**: All thresholds are read via `IOptions<ExchangeRateOptions>` and validated at startup (`ValidateOnStart()`). Config changes require an app restart.

---

## Architecture

```
GetOrLoadSnapshotAsync()          ← one ToListAsync per request; groups by (Provider, CurrencyCode)
        │                           WHERE QueryDate >= now - AnomalyWindowMinutes
        │                           TOP SnapshotRowsPerPair rows per pair (ORDER BY QueryDate DESC)
        │
        ├── Latest          = row with max QueryDate in the window
        └── AnomalyBaseline = avg BuyingPrice of all rows in the window except the latest;
                              null when only one row exists in the window

Provider status — 2-tier model:
  In snapshot  → EvaluateProviderStatus → Valid or Anomalous
  Absent from snapshot (no data within AnomalyWindowMinutes) → Missing

Display path:   GetDisplayRatesAsync / GetFiatTryRatesAsync
                  → GetPreferredRateAsync → snapshot lookup + EvaluateProviderStatus
                  Expected DB calls: 1  (snapshot load; all per-currency lookups are in-memory)

Validation path: ValidateExchangeRateAsync
                  → snapshot lookup only — no extra DB queries
                  Expected DB calls: 1 (shared with display path when both run in the same request)
```

---

## Configuration

### appsettings.json

```json
{
  "ExchangeRate": {
    "MaxDeviationPercentage": 5,
    "AnomalyWindowMinutes": 5,
    "UseFallbackProvider": true
  }
}
```

### Configuration Properties

| Property                 | Default | Range   | Description                                                                                                                                                                                                                        |
| ------------------------ | ------- | ------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `MaxDeviationPercentage` | 5       | 1–100   | % deviation from the anomaly baseline that triggers Anomalous status.                                                                                                                                                              |
| `AnomalyWindowMinutes`   | 5       | 1–43200 | Controls the DB query window and the anomaly detection baseline. Capped at 43200 (30 days) to prevent `DateTimeOffset` overflow from values approaching `int.MaxValue`. Only rows within this window are loaded into the snapshot. |
| `UseFallbackProvider`    | true    | —       | Allow Altinkaynak as fallback when Harem is not Valid.                                                                                                                                                                             |

**Startup validation**: `[Range]` attributes on `ExchangeRateOptions` are enforced at startup via `ValidateOnStart()`. Config is read once at startup via `IOptions<T>` — an app restart is required for changes to take effect.

---

## Provider Status

Each provider rate is evaluated to `ProviderStatus` by `EvaluateProviderStatus()`:

| Status      | Condition                                                                                 | Usable? |
| ----------- | ----------------------------------------------------------------------------------------- | ------- |
| `Missing`   | Provider absent from snapshot (no data within `AnomalyWindowMinutes`)                     | ❌      |
| `Anomalous` | In snapshot; `rate.BuyingPrice <= 0` OR `rate.SellingPrice <= 0` OR deviation > threshold | ❌      |
| `Valid`     | In snapshot; positive prices, within deviation tolerance (or no baseline — check skipped) | ✅      |

**Evaluation order**: Missing → Anomalous (zero price) → Anomalous (deviation) → Valid.

> **Note on single-row window (cold start / gap-resume)**: When only one row exists within the snapshot
> window (e.g. system startup, or data resuming after a gap longer than `AnomalyWindowMinutes`), the
> latest row has no prior rows to average — `AnomalyBaseline` is `null` and the anomaly deviation check
> is skipped. The rate is accepted as Valid if otherwise passing (fresh, positive prices). This is
> intentional: requiring a baseline at startup would deadlock the system. The zero-price guard still
> applies regardless of baseline availability.

---

## Operational Validity Logic (`DetermineOperationalValidity`)

```
Harem Valid?
  └── YES → use Harem price directly. Altinkaynak status is irrelevant.
  └── NO  → Altinkaynak Valid AND UseFallbackProvider?
              └── YES → LogWarning + use Altinkaynak (FallbackModeEnabled = true)
              └── NO  → GenerateRejectionReason → LogError (single call in ValidateExchangeRateAsync)
```

The `LogError` is emitted once by `ValidateExchangeRateAsync`, after `DetermineOperationalValidity`
returns — never inside `DetermineOperationalValidity` itself.

---

## Anomaly Detection Baseline

`GetOrLoadSnapshotAsync` computes `AnomalyBaseline` per `(Provider, CurrencyCode)` pair:

```csharp
// Exclude exactly the selected latest row by Id (unique per row). This is more precise than
// r.QueryDate < latest.QueryDate, which would also exclude other rows that share the same
// timestamp as 'latest' — they should still contribute to the baseline.
var baseline = g
    .Where(r => r.Id != latest.Id && r.BuyingPrice > 0)
    .Average(r => (decimal?)r.BuyingPrice);   // null when only the latest row exists in window
```

- Returns `null` when only one row exists in the window (the latest has no prior rows to average against).
- When `null`, the anomaly deviation check is skipped entirely — the rate evaluates as Valid if otherwise passing.
- Only rows with `BuyingPrice > 0` are included; zero prices are treated as data errors.

---

## Validation Scenarios

### Scenario 1: Harem Valid (Normal Operation)

```
HaremStatus:       Valid  (3,500₺, 2 min ago)
AltinkaynakStatus: Valid  (3,510₺, 1 min ago)  ← irrelevant

Result:
  ✅ IsValidForOperations = true
  ✅ Price = 3,500₺  (Harem)
  ✅ PreferredProvider = Harem
  ✅ FallbackModeEnabled = false
  ✅ RejectionReason = null
```

### Scenario 2: Harem Missing, Altinkaynak Valid, Fallback Enabled

```
HaremStatus:       Missing  (no data within AnomalyWindowMinutes)
AltinkaynakStatus: Valid    (3,485₺, 2 min ago)
UseFallbackProvider: true

Result:
  ✅ IsValidForOperations = true
  ⚠️ Price = 3,485₺  (Altinkaynak)
  ⚠️ PreferredProvider = Altinkaynak
  ⚠️ FallbackModeEnabled = true
  ✅ RejectionReason = null
```

### Scenario 3: Harem Anomalous, Fallback Disabled

```
HaremStatus:       Anomalous  (4,800₺, 2 min ago — 37 % deviation)
UseFallbackProvider: false

Result:
  ❌ IsValidForOperations = false
  ❌ RejectionReason = "Harem anomali tespit edildi, fallback kapalı"
```

### Scenario 4: Both Missing

```
HaremStatus:       Missing
AltinkaynakStatus: Missing

Result:
  ❌ IsValidForOperations = false
  ❌ RejectionReason = "Her iki kaynaktan da veri alınamıyor"
```

---

## CurrencyValidationResult Fields

| Field                  | Type             | Description                                          |
| ---------------------- | ---------------- | ---------------------------------------------------- |
| `HaremRate`            | `ExchangeRate?`  | Latest Harem record (may be old — for dashboard)     |
| `AltinkaynakRate`      | `ExchangeRate?`  | Latest Altinkaynak record (may be old)               |
| `HaremStatus`          | `ProviderStatus` | Evaluated status of the Harem rate                   |
| `AltinkaynakStatus`    | `ProviderStatus` | Evaluated status of the Altinkaynak rate             |
| `IsValidForOperations` | `bool`           | Whether data can be used for business operations     |
| `Price`                | `decimal?`       | Chosen buying price; null when invalid               |
| `PreferredProvider`    | `Provider`       | Harem / Altinkaynak / None                           |
| `FallbackModeEnabled`  | `bool`           | True when Altinkaynak is active due to Harem failure |
| `RejectionReason`      | `string?`        | Turkish human-readable reason for failure; null OK   |

---

## Key Source Files

| File                          | Role                                     |
| ----------------------------- | ---------------------------------------- |
| `ExchangeRateService.cs`      | Service implementation                   |
| `ExchangeRateOptions.cs`      | Configuration POCO with `[Range]` bounds |
| `CurrencyValidationResult.cs` | Validation result DTO                    |

---

## DB Query Budget (per HTTP request)

| Path                                    | Baseline | Extra                                    |
| --------------------------------------- | -------- | ---------------------------------------- |
| Display (product list / product detail) | 1        | 0                                        |
| Validation (health dashboard)           | 1        | 0 (snapshot reused, no fallback queries) |

The snapshot is shared — if both paths execute in the same request (unusual) the DB is hit only once.
Total rows per request: at most `SnapshotRowsPerPair × numPairs` = 30 × 8 = 240 rows.

---

_Last updated: simplified to 2-tier model (Valid/Anomalous/Missing); removed MaxStaleMinutes and Stale status; added per-pair row cap (30 rows), deterministic Id tie-breaker, Range[1,1440] cap with Math.Clamp guard, and status-first provider card colors. Last revised: 2026._
