# Exchange Rate Service Documentation

## Overview

`ExchangeRateService` is the **single source of truth** for all exchange rate validation logic in KuyumSmart. It implements multi-provider cross-validation with anomaly detection to ensure price reliability.

**NEW in Latest Version**: Service now **always returns raw data** from both providers (even if stale), along with detailed provider statuses and rejection reasons. This enables comprehensive dashboard displays while maintaining strict operational validation.

**Runtime Configuration**: All validation thresholds are configurable via `appsettings.json` and take effect immediately without restart (using `IOptionsSnapshot<ExchangeRateOptions>`).

## Architecture

```
┌─────────────────────────────────────────────────────────────┐
│                    ExchangeRateService                       │
│              namespace: Infrastructure.Services.ExchangeRates│
│                  (IOptionsSnapshot-backed)                   │
│                                                              │
│  ┌────────────────────────────────────────────────────┐    │
│  │  GetValidatedCurrencyRateAsync(CurrencyCode)       │    │
│  │  → health dashboard & detailed diagnostics         │    │
│  │                                                     │    │
│  │  1. Fetch RAW DATA from both providers (always)    │    │
│  │  2. Evaluate each provider's status independently   │    │
│  │  3. Calculate cross-provider metrics                │    │
│  │  4. Determine operational validity                  │    │
│  │  5. Generate rejection reason (if invalid)          │    │
│  │                                                     │    │
│  │  Returns: Result.Success(CurrencyValidationResult) │    │
│  │    ├─ HaremRate: ExchangeRate? (always populated)  │    │
│  │    ├─ AltinkaynakRate: ExchangeRate? (always)      │    │
│  │    ├─ HaremStatus: ProviderStatus                  │    │
│  │    ├─ AltinkaynakStatus: ProviderStatus            │    │
│  │    ├─ IsValidForOperations: bool                   │    │
│  │    ├─ Price: decimal?                              │    │
│  │    ├─ PreferredProvider: Provider                  │    │
│  │    ├─ ProvidersAgree: bool                         │    │
│  │    ├─ PriceDifference: decimal?                    │    │
│  │    ├─ FallbackModeEnabled: bool                    │    │
│  │    └─ RejectionReason: string?                     │    │
│  └────────────────────────────────────────────────────┘    │
│                                                              │
│  ┌────────────────────────────────────────────────────┐    │
│  │  GetDisplayRatesAsync(DisplayCurrency)             │    │
│  │  → product query handlers (price display/sort)     │    │
│  │                                                     │    │
│  │  Returns: DisplayRatesResult                       │    │
│  │    ├─ MetalRates: IReadOnlyDictionary<MetalType,   │    │
│  │    │      decimal?>                                │    │
│  │    │    ├─ [MetalType.Gold]   → XAU_TRY gram rate  │    │
│  │    │    └─ [MetalType.Silver] → XAG_TRY gram rate  │    │
│  │    └─ DisplayCurrencyRate: decimal?  (null for TRY or stale)  │    │
│  └────────────────────────────────────────────────────┘    │
│                                                              │
│  ┌────────────────────────────────────────────────────┐    │
│  │  GetFiatTryRatesAsync(IEnumerable<DisplayCurrency>)│    │
│  │  → FixedCostInfo product list enrichment & price sort │    │
│  │  Returns: Dictionary<DisplayCurrency, decimal?>    │    │
│  │    ├─ TRY → 1.0m                                   │    │
│  │    ├─ USD → USD_TRY selling rate (null if stale)   │    │
│  │    └─ EUR → EUR_TRY selling rate (null if stale)   │    │
│  └────────────────────────────────────────────────────┘    │
└─────────────────────────────────────────────────────────────┘
```

## Configuration

### appsettings.json

```json
{
  "ExchangeRate": {
    "MaxPriceDifferenceThreshold": 20,
    "MaxDeviationPercentage": 5,
    "MaxStaleMinutes": 15,
    "HistoricalAverageHours": 1,
    "UseFallbackProvider": true
  }
}
```

### Configuration Options

| Property                      | Default | Description                                                              |
| ----------------------------- | ------- | ------------------------------------------------------------------------ |
| `MaxPriceDifferenceThreshold` | 20 TL   | Maximum allowed price difference between Harem and Altinkaynak           |
| `MaxDeviationPercentage`      | 5%      | Maximum allowed deviation from historical average for anomaly detection  |
| `MaxStaleMinutes`             | 15 min  | Data freshness threshold - data older than this is considered stale      |
| `HistoricalAverageHours`      | 1 hour  | Time window for calculating historical average                           |
| `UseFallbackProvider`         | true    | Whether to use Altinkaynak as fallback when Harem is invalid/unavailable |

**Important**: Changes to `appsettings.json` take effect immediately (no restart required) thanks to `IOptionsSnapshot<ExchangeRateOptions>`.

## Provider Status Types

Each provider's data is evaluated independently and assigned one of these statuses:

### ProviderStatus Enum

| Status      | Description                                                              | Can Be Used? |
| ----------- | ------------------------------------------------------------------------ | ------------ |
| `Valid`     | Data is fresh (≤15 min) and passes anomaly detection (≤5% deviation)     | ✅ Yes       |
| `Stale`     | Data exists but is too old (>15 min). Shows on dashboard but not for ops | ❌ No        |
| `Anomalous` | Data is fresh but deviates significantly from historical average (>5%)   | ❌ No        |
| `Missing`   | No data available from this provider (never fetched or connection issue) | ❌ No        |

**Dashboard Display**: All statuses are returned to frontend for comprehensive visibility, even when operations cannot be performed.

## Validation Strategy

### Overview

The service follows a **6-step validation process**:

1. **Fetch Raw Data**: Always get latest data from both providers (no freshness filter)
2. **Compute Historical Baselines**: Harem history fetched when Harem is fresh. Altinkaynak history fetched **only when Harem is NOT fresh** (fallback path). See [Anomaly Detection Baseline](#anomaly-detection-baseline).
3. **Evaluate Provider Status**: Assign status (Valid/Stale/Anomalous/Missing) to each provider
4. **Cross-Provider Metrics**: Calculate price difference and agreement status
5. **Operational Validity**: Determine if data can be used for business operations
6. **Rejection Reason**: Generate human-readable explanation if invalid
7. **Return Comprehensive Result**: Include all raw data + validation details

### Data Freshness Check

- **Threshold**: Configurable via `MaxStaleMinutes` (default: 15 minutes)
- **Raw Data**: Always fetched regardless of age (for dashboard display)
- **Validation**: Only fresh data (≤15 min) can be marked as `Valid` status
- Queries use optimized index: `(Provider, CurrencyCode, QueryDate DESC)`

### Anomaly Detection Baseline

Each provider is evaluated against its **own** historical average (self-consistency check).

| Provider    | Baseline Used             | When Fetched                                     |
| ----------- | ------------------------- | ------------------------------------------------ |
| Harem       | Harem's own history       | Always when Harem rate is fresh                  |
| Altinkaynak | Altinkaynak's own history | **Only when Harem is NOT fresh** (fallback path) |

Altinkaynak history is NOT fetched in the normal Harem-healthy scenario because:

- Harem valid → Harem is used directly; Altinkaynak status never drives the decision.
- History fetch for Altinkaynak in the happy path is an unused DB round-trip.
- `priceDifference` is still calculated and returned for **dashboard telemetry** but does not block operations when Harem is valid.

**DB query strategy**: 3 DB calls in the common case (Harem healthy): 2 latest-rate reads + 1 Harem history. Altinkaynak history adds a 4th call only in the fallback scenario.

### Provider Status Evaluation (Individual)

Each provider is evaluated independently against its assigned baseline:

```csharp
ProviderStatus =
    rate == null             → Missing
    rate.Age > 15min         → Stale
    deviation > 5%           → Anomalous  (skipped when baseline is null)
    otherwise                → Valid
```

### Cross-Provider Validation Scenarios

### Cross-Provider Validation Scenarios

**CRITICAL: Harem-Centric Logic**

- Harem is the PRIMARY source — if `HaremStatus == Valid`, Harem is **always** used. No cross-provider veto.
- `priceDifference` between providers is tracked and logged for dashboard telemetry but does **not** reject valid Harem data.
- Altinkaynak can only be used when Harem is not Valid AND `UseFallbackProvider == true`

> **Why no "both valid disagree → reject"?**
> An Altinkaynak glitch while Harem is healthy would produce a large `priceDifference` and reject good Harem data — false positive. Harem self-consistency (anomaly check vs. its own history) is the right gate for trusting Harem, not a secondary provider's opinion.

#### Scenario 1: Harem Valid (Normal Operation)

```
HaremStatus: Valid (3,500₺, 2min ago)
AltinkaynakStatus: Valid (3,510₺, 1min ago) or any other status
PriceDifference: 10₺ (tracked for telemetry, not used for gating)

Result:
  ✅ IsValidForOperations = true
  ✅ BestPrice = 3,500₺
  ✅ PreferredProvider = Harem
  ✅ FallbackModeEnabled = false
  ✅ RejectionReason = null

Dashboard: 🟢 Normal - "Fiyat Farkı: 10₺" (informational only)
```

#### Scenario 2: Harem Valid + Altinkaynak Absent

```
HaremStatus: Valid (3,500₺, 2min ago)
AltinkaynakStatus: Missing

Result:
  ✅ IsValidForOperations = true
  ✅ BestPrice = 3,500₺
  ✅ PreferredProvider = Harem
  ✅ ProvidersAgree = false (no cross-validation possible — absent provider treated as disagreement)
  ✅ FallbackModeEnabled = false
  ✅ RejectionReason = null

Dashboard: 🟢 Normal - "Altınkaynak veri yok (cross-validation yapılamadı)"
```

#### Scenario 3: Harem Stale, Altinkaynak Valid, Fallback Enabled

```
HaremStatus: Stale (3,500₺, 3 hours ago)
AltinkaynakStatus: Valid (3,485₺, 2min ago)
UseFallbackProvider: true

Result:
  ✅ IsValidForOperations = true
  ⚠️ BestPrice = 3,485₺
  ⚠️ PreferredProvider = Altinkaynak
  ⚠️ FallbackModeEnabled = true
  ✅ RejectionReason = null

Dashboard: 🟡 Fallback Mode - "Harem güncel değil (3 saat önce)"
```

#### Scenario 4: Harem Anomalous, Altinkaynak Valid, Fallback Disabled

```
HaremStatus: Anomalous (4,800₺, 2min ago, %38 sapma)
AltinkaynakStatus: Valid (3,485₺, 1min ago)
UseFallbackProvider: false

Result:
  ❌ IsValidForOperations = false
  ❌ BestPrice = null
  ❌ PreferredProvider = null
  ❌ FallbackModeEnabled = false
  ❌ RejectionReason = "Harem anomali tespit edildi (%38 sapma), fallback kapalı"

Dashboard: 🔴 İşlem Yapılamaz - Shows both provider data + rejection reason
  - Harem: 4,800₺ [🔴 Anomali]
  - Altinkaynak: 3,485₺ [🟢 Geçerli]
```

#### Scenario 5: Both Stale

```
HaremStatus: Stale (3,500₺, 3 hours ago)
AltinkaynakStatus: Stale (3,485₺, 2 hours ago)

Result:
  ❌ IsValidForOperations = false
  ❌ BestPrice = null
  ❌ RejectionReason = "Her iki kaynak da güncel değil (Harem: 3 saat önce, Altinkaynak: 2 saat önce)"

Dashboard: 🟡 İşlem Yapılamaz - Shows stale data with timestamps
  - Harem: 3,500₺ [🟡 Eski Veri - 3 saat önce]
  - Altinkaynak: 3,485₺ [🟡 Eski Veri - 2 saat önce]
```

#### Scenario 5: Both Missing

```
HaremStatus: Missing
AltinkaynakStatus: Missing

Result:
  ❌ IsValidForOperations = false
  ❌ RejectionReason = "Her iki kaynaktan da veri alınamıyor"

Dashboard: 🔴 Kritik - Veri akışı kesildi
```

## Frontend Integration

### Complete CurrencyValidationResult Structure

```typescript
export interface CurrencyValidationResult {
  // Raw Data (always available for dashboard display)
  haremRate?: ExchangeRate;
  altinkaynakRate?: ExchangeRate;

  // Provider Status (individual evaluation)
  haremStatus: "Valid" | "Stale" | "Anomalous" | "Missing";
  altinkaynakStatus: "Valid" | "Stale" | "Anomalous" | "Missing";

  // Validation Result (can operations be performed?)
  isValidForOperations: boolean;
  bestPrice?: number;
  preferredProvider?: "Harem" | "Altinkaynak";

  // Cross-Provider Comparison
  providersAgree: boolean;
  priceDifference?: number;

  // Operational Flags
  fallbackModeEnabled: boolean;

  // Rejection Details
  rejectionReason?: string;
}
```

### Dashboard Display Logic

#### Provider Status Badge

```typescript
function getProviderBadge(status: ProviderStatus, rate?: ExchangeRate) {
  const timeAgo = rate ? formatTimeAgo(rate.queryDate) : "N/A";

  switch (status) {
    case "Valid":
      return { color: "success", icon: "🟢", text: "Aktif", detail: timeAgo };
    case "Stale":
      return { color: "warning", icon: "🟡", text: "Eski Veri", detail: timeAgo };
    case "Anomalous":
      return { color: "error", icon: "🔴", text: "Anomali", detail: "Geçmiş verilerle uyumsuz" };
    case "Missing":
      return { color: "error", icon: "⚫", text: "Veri Yok", detail: "Hiç veri alınmadı" };
  }
}
```

#### System Status Badge

```typescript
function getSystemStatus(result: CurrencyValidationResult) {
  // Priority 1: Operations invalid
  if (!result.isValidForOperations) {
    return {
      severity: "error",
      icon: "❌",
      title: "İŞLEM YAPILAMAZ",
      message: result.rejectionReason,
    };
  }

  // Priority 2: Fallback mode
  if (result.fallbackModeEnabled) {
    return {
      severity: "warning",
      icon: "⚠️",
      title: "FALLBACK MOD AKTIF",
      message: "Harem kaynak kullanılamıyor, Altinkaynak kullanılıyor",
    };
  }

  // Priority 3: Price disagreement
  if (!result.providersAgree && result.priceDifference) {
    return {
      severity: "info",
      icon: "ℹ️",
      title: "Fiyat Farkı",
      message: `Kaynaklar arası ${result.priceDifference.toFixed(2)}₺ fark var`,
    };
  }

  // All good
  return {
    severity: "success",
    icon: "✅",
    title: "Normal",
    message: null,
  };
}
```

### Example Dashboard Component

```typescript
<p-card header="ALTIN (XAU/TRY)">
  <!-- System Status Banner -->
  <p-message
    [severity]="systemStatus.severity"
    [text]="systemStatus.title + (systemStatus.message ? ': ' + systemStatus.message : '')" />

  <!-- Harem Provider -->
  <div class="provider-row">
    <span class="provider-name">Harem</span>
    <span class="price">{{ result.haremRate?.buyingPrice | currency:'₺' }}</span>
    <p-tag
      [severity]="haremBadge.color"
      [value]="haremBadge.text" />
    <span class="time-ago">{{ haremBadge.detail }}</span>
  </div>

  <!-- Altinkaynak Provider -->
  <div class="provider-row">
    <span class="provider-name">Altinkaynak</span>
    <span class="price">{{ result.altinkaynakRate?.buyingPrice | currency:'₺' }}</span>
    <p-tag
      [severity]="altinBadge.color"
      [value]="altinBadge.text" />
    <span class="time-ago">{{ altinBadge.detail }}</span>
  </div>

  <!-- Price Difference (if both available) -->
  <div *ngIf="result.priceDifference" class="price-diff">
    Fiyat Farkı: {{ result.priceDifference | currency:'₺' }}
  </div>

  <!-- Active Price (if valid for operations) -->
  <div *ngIf="result.isValidForOperations" class="active-price">
    <strong>Kullanılan Fiyat:</strong>
    {{ result.bestPrice | currency:'₺' }}
    ({{ result.preferredProvider }})
  </div>
</p-card>
```

## Performance Characteristics

- **Provider Queries**: Sequential (DbContext not thread-safe), 2 index seeks
- **Historical Average**: Harem history always when Harem is fresh; Altinkaynak history only in fallback scenario (~1200 rows each, 1 hour × 3 sec interval)
- **Total DB Calls**: 2 (both absent/stale) / 3 (Harem fresh, normal case) / 4 (Harem stale, Altinkaynak fresh, fallback path)
- **Index Usage**:
  - `(Provider, CurrencyCode, QueryDate DESC)` — provider latest-rate queries
  - `(Provider, CurrencyCode, QueryDate)` — historical average aggregation

## Usage Examples

### Health Check (GetHealthQuery)

```csharp
// Call once per currency, get both provider statuses
var goldResult = await exchangeRateService.GetValidatedCurrencyRateAsync(
    CurrencyCode.XAU_TRY,
    cancellationToken
);

if (goldResult.IsSuccess)
{
    var validation = goldResult.Value;

    // Extract Harem status
    var haremHealthy = validation.HaremRate != null;
    var haremPrice = validation.HaremRate?.BuyingPrice;

    // Extract Altinkaynak status
    var altinkaynakHealthy = validation.AltinkaynakRate != null;
    var altinkaynakPrice = validation.AltinkaynakRate?.BuyingPrice;

    // Cross-validation status
    var agreement = validation.ProvidersAgree ? "Agreed" : $"Disagreed ({validation.PriceDifference} TL)";
    var selectedSource = validation.PreferredProvider;
}
```

### Business Logic (Simple Price Usage)

```csharp
// Get validated gold price for calculations
var result = await exchangeRateService.GetCurrentGoldRateAsync();

if (result.IsSuccess)
{
    decimal goldPrice = result.Value; // BestPrice from validation
    // Use in calculations...
}
```

## Error Handling

### Error Types

| Error                                    | Cause                                                   | Resolution                                    |
| ---------------------------------------- | ------------------------------------------------------- | --------------------------------------------- |
| `ExchangeRateErrors.InvalidData`         | Harem stale/anomalous and no valid Altinkaynak fallback | Check data ingestion pipeline; admin override |
| `ExchangeRateErrors.GoldRateUnavailable` | Gold rate unavailable at sort-by-price query time       | Wait for data ingestion                       |

### Error Response Structure

```csharp
// Returned by GetFiatTryRatesAsync / ToMetalRate when no valid rate is available
Result.Failure<decimal>(ExchangeRateErrors.InvalidData)
    → Error.Code:        "ExchangeRate.Query.InvalidData"
    → Error.Description: "No operationally valid gold exchange rate is available right now."
```

## Health Check Integration

The service powers the `/api/admin/health` endpoint with the following mapping:

```
CurrencyValidationResult → CurrencyStatusDto (per provider)
    ├─ HasData = (HaremRate/AltinkaynakRate != null)
    ├─ IsStale = !HasData
    ├─ BuyingPrice = rate?.BuyingPrice
    ├─ SellingPrice = rate?.SellingPrice
    ├─ LastDataReceived = rate?.QueryDate
    └─ ErrorMessage = ProvidersAgree ? null : "Price difference: {diff} TL"
```

## Dashboard Display Logic

### Provider Status Colors

- **Green (Healthy)**: HasData = true, validated by service
- **Amber (Warning)**: Single provider mode OR price disagreement
- **Red (Unhealthy)**: HasData = false OR validation failed

### Status Messages

```typescript
// Both providers agree
"OK" + green check

// Price disagreement but both valid
"⚠️ Price difference: 25.50 TL" + amber warning

// Provider missing
"No data from this provider" + red x

// Anomaly detected
"Anomalous price detected" + red alert
```

## Testing Scenarios

## Testing Scenarios

### Unit Test Coverage

1. ✅ **Harem Valid** - Normal operation, use Harem regardless of Altinkaynak status
2. ✅ **Harem Stale + Altinkaynak Valid + Fallback=true** - Use Altinkaynak, FallbackMode=true
3. ❌ **Harem Stale + Altinkaynak Valid + Fallback=false** - Reject with reason
4. ❌ **Harem Anomalous + Altinkaynak Valid + Fallback=false** - Reject with reason
5. ✅ **Harem Anomalous + Altinkaynak Valid + Fallback=true** - Use Altinkaynak, FallbackMode=true
6. ❌ **Both Stale** - Reject, return both provider data for dashboard
7. ❌ **Both Missing** - Reject with "no data" reason
8. ❌ **Both Anomalous** - Reject with detailed deviation percentages
9. ✅ **Both Valid + Agree** - Use Harem, ProvidersAgree=true
10. ✅ **Both Valid + Disagree** - Use Harem, ProvidersAgree=false

### Integration Test Scenarios

- Historical average calculation accuracy
- Provider status evaluation with edge cases (exactly 15min old)
- Rejection reason generation for all failure modes
- Dashboard display with mixed provider statuses
- Concurrent request handling

## Key Takeaways

### ✨ What Changed in Latest Version

**Before** (Old Design):

- Only returned fresh data OR error
- No visibility into WHY validation failed
- Dashboard couldn't show stale data
- Limited error context

**After** (New Design):

- ✅ **Always returns raw data** from both providers (stale or not)
- ✅ **Individual provider status** (Valid/Stale/Anomalous/Missing)
- ✅ **Detailed rejection reasons** (human-readable Turkish messages)
- ✅ **Dashboard can show everything** - prices, timestamps, status badges
- ✅ **Operational validation separate** from data availability

### 🎯 Design Principles

1. **Separation of Concerns**: Raw data ≠ Validated data
2. **Always Informative**: Even failures return useful information
3. **Dashboard First**: UI can show comprehensive status regardless of validation
4. **Explicit Over Implicit**: Clear flags (FallbackModeEnabled, IsValidForOperations)
5. **User-Friendly Errors**: Turkish rejection reasons for support/debugging

### 📊 Performance Characteristics

- **Provider Queries**: 2 separate queries (no freshness filter), optimized index seeks
- **Historical Average**: Harem history always when Harem is fresh; Altinkaynak history only in fallback scenario (~1200 rows each, 1 hour × 3 sec interval)
- **Status Evaluation**: In-memory calculations, no additional DB calls
- **Total DB Calls**: 2 (both absent/stale) / 3 (Harem fresh, normal case) / 4 (Harem stale, Altinkaynak fresh, fallback path)

### 🔒 Security Considerations

- **Harem-Centric**: Primary source preference protects against price manipulation
- **Anomaly Detection**: Each provider validated against its own history. Altinkaynak history fetched only in the fallback path (Harem not fresh).
- **Fallback Control**: `UseFallbackProvider` flag allows strict mode
- **Audit Trail**: Comprehensive logging of all validation decisions

### Integration Test Scenarios

- Historical average calculation accuracy
- Index seek performance validation
- Concurrent request handling (sequential query verification)

## Future Enhancements

### Planned

- [ ] Remove 30-day override after production data available
- [ ] Add configurable thresholds per currency type
- [ ] Implement price trend analysis (3-provider validation)
- [ ] Cache validation results (5-second TTL)

### Under Consideration

- [ ] Machine learning anomaly detection
- [ ] Provider reliability scoring
- [ ] Automatic threshold adjustment based on volatility
- [ ] Real-time alerting on validation failures

## Related Documentation

- [Health Check API](../Application/Admin/Health/README.md)
- [Domain Errors](../../Domain/ExchangeRates/ExchangeRateErrors.cs)
- [Database Schema](../Data/Configurations/ExchangeRateConfiguration.cs)

---

**Last Updated**: December 2025  
**Maintained By**: Backend Team  
**Review Cycle**: Quarterly
