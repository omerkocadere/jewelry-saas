# Health Check Logic Documentation

## Overview

The health check endpoint evaluates system health based on **Harem (primary provider)** availability and data quality. The system is **Harem-centric**: business operations depend on Harem's gold and USD rates being available and validated.

## Architecture

```
┌─────────────────────────────────────────────────────────────────┐
│                      Health Check Flow                           │
│                                                                  │
│  GetHealthQuery                                                  │
│       │                                                          │
│       ├─► ExchangeRateService.GetValidatedCurrencyRateAsync()  │
│       │   (Gold - XAU_TRY)                                      │
│       │        │                                                 │
│       │        ├─► Fetch Harem rate                             │
│       │        ├─► Fetch Altinkaynak rate                       │
│       │        ├─► Cross-validate (if both available)           │
│       │        ├─► Historical average validation                │
│       │        └─► Return CurrencyValidationResult              │
│       │                                                          │
│       ├─► ExchangeRateService.GetValidatedCurrencyRateAsync()  │
│       │   (USD - USD_TRY)                                       │
│       │        │                                                 │
│       │        └─► Same validation flow                         │
│       │                                                          │
│       └─► Determine HealthStatus                                │
│           (Harem Gold + Harem USD = Healthy)                    │
└─────────────────────────────────────────────────────────────────┘
```

## Health Status Decision Tree

### Status Calculation (Harem-Centric)

```
Harem Healthy = (Harem Gold HasData) AND (Harem USD HasData)
Altinkaynak Healthy = (Altinkaynak Gold HasData) AND (Altinkaynak USD HasData)

Status = switch (Harem Healthy, Altinkaynak Healthy)
{
    (true,  _)     => Healthy     // ✅ Primary working (Altinkaynak irrelevant)
    (false, true)  => Degraded    // ⚠️ Fallback mode (using secondary)
    (false, false) => Unhealthy   // ❌ Both providers failed
}
```

### Key Principle

**Harem is the primary source.** As long as Harem's gold and USD rates pass validation (cross-provider OR historical), the system is healthy regardless of Altinkaynak's status.

## Validation Layers (ExchangeRateService)

### Layer 1: Data Freshness

- **Check**: Is data recent enough?
- **Threshold**: `MaxStaleMinutes` (default: 15 minutes)
- **Current Override**: 30 days (development mode)
- **Failure**: `ExchangeRateErrors.RatesStale`

### Layer 2: Cross-Provider Validation (Both Sources Available)

- **Check**: Price difference between Harem and Altinkaynak
- **Threshold**: `MaxPriceDifferenceThreshold` (default: 20 TL)
- **Pass**: Both providers agree → Use Harem (primary)
- **Fail**: Proceed to Layer 3 (historical validation)

### Layer 3: Historical Average Validation

- **Check**: Compare current price to 1-hour historical average
- **Threshold**: `MaxDeviationPercentage` (default: 5%)
- **Pass**: Provider's price is within 5% of historical average
- **Fail**: `ExchangeRateErrors.AnomalousPriceDetected`

### Layer 4: Provider Selection

- **Data Fetching**: ALWAYS queries both Harem and Altinkaynak (for cross-validation)
- **Priority**: Always prefer Harem if validated
- **Fallback**: Use Altinkaynak only if:
  - Harem is unavailable, AND
  - `UseFallbackProvider` configuration is `true` (default)
- **Strict Mode**: If `UseFallbackProvider = false`, system returns error when Harem is down
  - Note: Altinkaynak data is still fetched (for cross-validation when Harem is available)
  - But cannot be used as standalone fallback source
- **Result**: `CurrencyValidationResult` with both provider rates + selected price

## Complete Scenarios

### Scenario 1: Perfect Health ✅

```
Input:
  Harem Gold: 5800 TL (fresh)
  Harem USD: 42 TL (fresh)
  Altinkaynak Gold: 5810 TL (fresh)
  Altinkaynak USD: 42.5 TL (fresh)

Validation:
  Gold: |5800 - 5810| = 10 TL ≤ 20 TL ✅ (Cross-provider agreement)
  USD: |42 - 42.5| = 0.5 TL ≤ 20 TL ✅ (Cross-provider agreement)

Result:
  Harem Gold.HasData = true
  Harem USD.HasData = true
  → Status = Healthy
  → Dashboard shows: Green status, both currencies active
```

### Scenario 2: Harem Validated by Historical Data ✅

```
Input:
  Harem Gold: 5800 TL (fresh)
  Harem USD: 42 TL (fresh)
  Altinkaynak: No data ❌
  Historical Avg Gold: 5780 TL
  Historical Avg USD: 41.5 TL

Validation:
  Gold: Cross-validation skipped (no Altinkaynak)
        → Historical: |5800 - 5780| / 5780 = 0.35% ≤ 5% ✅
  USD: Historical: |42 - 41.5| / 41.5 = 1.2% ≤ 5% ✅

Result:
  Harem Gold.HasData = true
  Harem USD.HasData = true
  → Status = Healthy (Altinkaynak not needed)
  → Dashboard shows: Green status, Altinkaynak section empty
```

### Scenario 3: Harem Anomalous ❌

```
Input:
  Harem Gold: 5800 TL (fresh)
  Harem USD: 42 TL (fresh)
  Altinkaynak: No data ❌
  Historical Avg Gold: 3080 TL
  Historical Avg USD: 35 TL

Validation:
  Gold: Cross-validation skipped (no Altinkaynak)
        → Historical: |5800 - 3080| / 3080 = 88% > 5% ❌
  USD: Historical: |42 - 35| / 35 = 20% > 5% ❌

Result:
  goldResult = Result.Failure (ExchangeRateErrors.AnomalousPriceDetected)
  usdResult = Result.Failure (ExchangeRateErrors.AnomalousPriceDetected)
  → Harem Gold.HasData = false
  → Harem USD.HasData = false
  → Status = Unhealthy
  → Dashboard shows: Red status, error: "Anomalous price detected"
```

### Scenario 4: Price Disagreement, Harem Valid ⚠️

```
Input:
  Harem Gold: 5800 TL (fresh)
  Altinkaynak Gold: 6000 TL (fresh)
  Historical Avg: 5780 TL

Validation:
  Cross-validation: |5800 - 6000| = 200 TL > 20 TL ❌
  → Check Harem: |5800 - 5780| / 5780 = 0.35% ≤ 5% ✅
  → Check Altinkaynak: |6000 - 5780| / 5780 = 3.8% ≤ 5% ✅

Result:
  PreferredProvider = Harem (primary + valid)
  ProvidersAgree = false
  PriceDifference = 200 TL
  → Harem Gold.HasData = true
  → Status = Healthy
  → Dashboard shows: Green status with RED message "Fiyat Farkı: 200.00 ₺"
```

### Scenario 5: Harem Invalid, Fallback to Altinkaynak ⚠️

```
Input:
  Harem Gold: 6200 TL (anomalous)
  Altinkaynak Gold: 5800 TL (fresh)
  Historical Avg: 5780 TL

Validation:
  Cross-validation: |6200 - 5800| = 400 TL > 20 TL ❌
  → Check Harem: |6200 - 5780| / 5780 = 7.3% > 5% ❌
  → Check Altinkaynak: |5800 - 5780| / 5780 = 0.35% ≤ 5% ✅

Result:
  PreferredProvider = Altinkaynak (Harem rejected)
  → Harem Gold.HasData = true (but marked with error)
  → Altinkaynak Gold.HasData = true
  → Status = Healthy (Altinkaynak used as primary)
  → Dashboard shows: Harem with error message, Altinkaynak active
```

### Scenario 6: Fallback Mode (Harem Down) ⚠️

```
Input:
  Harem: No data ❌
  Altinkaynak Gold: 5800 TL (fresh)
  Altinkaynak USD: 42 TL (fresh)
  Historical Avg Gold: 5780 TL
  Historical Avg USD: 41.5 TL

Validation:
  Altinkaynak Gold: |5800 - 5780| / 5780 = 0.35% ≤ 5% ✅
  Altinkaynak USD: |42 - 41.5| / 41.5 = 1.2% ≤ 5% ✅

Result:
  Harem Gold.HasData = false
  Harem USD.HasData = false
  Altinkaynak Gold.HasData = true
  Altinkaynak USD.HasData = true
  → Status = Degraded (primary down, using fallback)
  → Dashboard shows: Harem section empty/red, Altinkaynak active with warning

**Note**: If `UseFallbackProvider = false` in configuration, this scenario would result in `Status = Unhealthy` instead, with no fallback data displayed.
```

### Scenario 7: Both Providers Failed ❌

```
Input:
  Harem: No data ❌
  Altinkaynak: No data ❌

Result:
  goldResult = Result.Failure (ExchangeRateErrors.RatesStale)
  usdResult = Result.Failure (ExchangeRateErrors.RatesStale)
  → Harem Gold.HasData = false
  → Harem USD.HasData = false
  → Altinkaynak Gold.HasData = false
  → Altinkaynak USD.HasData = false
  → Status = Unhealthy
  → Dashboard shows: Both sections red, error: "No fresh data available"
```

## Frontend Display Logic

### CurrencyStatusDto Fields

```typescript
interface CurrencyStatusDto {
  hasData: boolean; // Provider has validated data
  lastDataReceived?: Date; // Last update timestamp
  isStale: boolean; // Data older than MaxStaleMinutes
  buyingPrice?: number; // Validated price
  sellingPrice?: number; // Validated price
  errorMessage?: string; // Validation error or price disagreement
  priceDifference?: number; // Price diff with other provider (TL)
  providersAgree?: boolean; // true if diff ≤ threshold
}
```

### Price Difference Message

```typescript
// Display logic in currency-status-card.html
@if (data().status.hasData) {
  <p-message
    [severity]="calculateSeverity()"
    [text]="calculateMessage()"
    size="small"
    variant="simple"
  />
}

calculateSeverity() {
  if (priceDifference === null) return 'secondary';  // Gray: Cannot calculate
  return providersAgree ? 'success' : 'error';       // Green/Red
}

calculateMessage() {
  if (priceDifference === null) return 'Fiyat Farkı: Hesaplanamadı';
  return `Fiyat Farkı: ${priceDifference.toFixed(2)} ₺`;
}
```

## Troubleshooting Guide

### Dashboard Shows "Unhealthy" ❌

**Check 1: Are both providers down?**

```sql
-- Query last data from each provider
SELECT Provider, CurrencyCode, MAX(QueryDate) as LastUpdate
FROM ExchangeRates
WHERE CurrencyCode IN ('XAU_TRY', 'USD_TRY')
GROUP BY Provider, CurrencyCode
```

**Check 2: Is Harem data anomalous?**

```sql
-- Check Harem's latest vs historical average
SELECT
    CurrencyCode,
    BuyingPrice as Current,
    (SELECT AVG(BuyingPrice)
     FROM ExchangeRates e2
     WHERE e2.CurrencyCode = e1.CurrencyCode
       AND e2.QueryDate >= DATEADD(HOUR, -1, GETDATE())
    ) as HistoricalAvg,
    ABS(BuyingPrice - (
        SELECT AVG(BuyingPrice)
        FROM ExchangeRates e2
        WHERE e2.CurrencyCode = e1.CurrencyCode
          AND e2.QueryDate >= DATEADD(HOUR, -1, GETDATE())
    )) / (
        SELECT AVG(BuyingPrice)
        FROM ExchangeRates e2
        WHERE e2.CurrencyCode = e1.CurrencyCode
          AND e2.QueryDate >= DATEADD(HOUR, -1, GETDATE())
    ) * 100 as DeviationPercentage
FROM ExchangeRates e1
WHERE Provider = 'Harem'
  AND CurrencyCode IN ('XAU_TRY', 'USD_TRY')
  AND QueryDate = (
      SELECT MAX(QueryDate)
      FROM ExchangeRates
      WHERE Provider = 'Harem'
        AND CurrencyCode = e1.CurrencyCode
  )
```

**Check 3: Review logs**

```powershell
# Search for validation errors in logs
Get-Content Api/Logs/log-*.txt | Select-String "ExchangeRateService|Health check failed|Anomalous"
```

### Dashboard Shows "Degraded" ⚠️

**Root Cause**: Harem is down, system running on Altinkaynak

**Action Items**:

1. Check Harem data fetcher service status
2. Verify Harem API connectivity
3. Review Harem's last successful update timestamp
4. Monitor Altinkaynak data quality while in fallback mode

### Dashboard Shows Red Price Difference Message

**Root Cause**: Providers disagree (difference > 20 TL threshold)

**Action Items**:

1. Compare current prices with historical average
2. Check which provider is anomalous
3. Review recent market conditions (gold price volatility)
4. Consider adjusting `MaxPriceDifferenceThreshold` in appsettings.json if market conditions changed

## Configuration Tuning

### When to Adjust Thresholds

| Scenario                                                 | Action                    | Config Setting                    |
| -------------------------------------------------------- | ------------------------- | --------------------------------- |
| Frequent "price disagreement" warnings in stable market  | Decrease threshold        | `MaxPriceDifferenceThreshold: 15` |
| Missing legitimate price changes during volatile market  | Increase threshold        | `MaxPriceDifferenceThreshold: 30` |
| False anomaly alerts (market moved significantly)        | Increase deviation %      | `MaxDeviationPercentage: 8`       |
| Want stricter anomaly detection                          | Decrease deviation %      | `MaxDeviationPercentage: 3`       |
| Data fetcher delayed but operational                     | Increase staleness window | `MaxStaleMinutes: 20`             |
| **Want system to fail when Harem is down (strict mode)** | **Disable fallback**      | **`UseFallbackProvider: false`**  |
| **Want resilient system with Altinkaynak fallback**      | **Enable fallback**       | **`UseFallbackProvider: true`**   |

**Note**: All config changes in `appsettings.json` take effect immediately (no restart required).

## Related Documentation

- **ExchangeRateService Logic**: `Infrastructure/Services/EXCHANGE-RATE-SERVICE.md`
- **Configuration Options**: `Infrastructure/Services/ExchangeRateOptions.cs`
- **Domain Models**: `Domain/ExchangeRates/CurrencyValidationResult.cs`
- **API Endpoint**: `Api/Endpoints/Admin/Health.cs`
