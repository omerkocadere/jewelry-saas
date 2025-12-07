# Exchange Rate Service Documentation

## Overview

`ExchangeRateService` is the **single source of truth** for all exchange rate validation logic in KuyumSmart. It implements multi-provider cross-validation with anomaly detection to ensure price reliability.

**Runtime Configuration**: All validation thresholds are configurable via `appsettings.json` and take effect immediately without restart (using `IOptionsSnapshot<ExchangeRateOptions>`).

## Architecture

```
┌─────────────────────────────────────────────────────────────┐
│                    ExchangeRateService                       │
│                  (IOptionsSnapshot-backed)                   │
│                                                              │
│  ┌────────────────────────────────────────────────────┐    │
│  │  GetValidatedCurrencyRateAsync(CurrencyCode)       │    │
│  │                                                     │    │
│  │  1. Fetch latest rates from both providers         │    │
│  │  2. Cross-validate (price diff ≤ configurable)    │    │
│  │  3. Anomaly detection (historical avg)             │    │
│  │  4. Select best source                             │    │
│  │                                                     │    │
│  │  Returns: CurrencyValidationResult                 │    │
│  │    ├─ HaremRate: ExchangeRate?                     │    │
│  │    ├─ AltinkaynakRate: ExchangeRate?               │    │
│  │    ├─ BestPrice: decimal                           │    │
│  │    ├─ PreferredProvider: Provider                  │    │
│  │    ├─ ProvidersAgree: bool                         │    │
│  │    └─ PriceDifference: decimal?                    │    │
│  └────────────────────────────────────────────────────┘    │
│                                                              │
│  ┌────────────────────────────────────────────────────┐    │
│  │  GetCurrentGoldRateAsync()                         │    │
│  │  Convenience wrapper → returns only BestPrice      │    │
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
    "HistoricalAverageHours": 1
  }
}
```

### Configuration Options

| Property                      | Default | Description                                                             |
| ----------------------------- | ------- | ----------------------------------------------------------------------- |
| `MaxPriceDifferenceThreshold` | 20 TL   | Maximum allowed price difference between Harem and Altinkaynak          |
| `MaxDeviationPercentage`      | 5%      | Maximum allowed deviation from historical average for anomaly detection |
| `MaxStaleMinutes`             | 15 min  | Data freshness threshold - data older than this is rejected             |
| `HistoricalAverageHours`      | 1 hour  | Time window for calculating historical average                          |

**Important**: Changes to `appsettings.json` take effect immediately (no restart required) thanks to `IOptionsSnapshot<ExchangeRateOptions>`.

## Validation Strategy

### 1. Data Freshness Check

- **Threshold**: Configurable via `MaxStaleMinutes` (default: 15 minutes)
- **Current Override**: 30 days (temporary for development - see TODO in code)
- **Production Fix**: Change `freshnessThreshold` to `now.AddMinutes(-Options.MaxStaleMinutes)`
- Queries use optimized index: `(Provider, CurrencyCode, QueryDate DESC)`

### 2. Cross-Provider Validation (Both Sources Available)

#### Scenario A: Providers Agree

```
Harem: 3500 TL
Altinkaynak: 3510 TL
Difference: 10 TL (≤ MaxPriceDifferenceThreshold)

Result:
  ✅ ProvidersAgree = true
  ✅ PreferredProvider = Harem (default primary)
  ✅ BestPrice = 3500 TL
  ✅ PriceDifference = 10 TL
```

#### Scenario B: Providers Disagree - Validate Against Historical Average

```
Harem: 3500 TL
Altinkaynak: 3600 TL
Difference: 100 TL (> MaxPriceDifferenceThreshold)
Historical Average: 3480 TL

Harem Deviation: |3500 - 3480| / 3480 = 0.57% ✅ (≤ MaxDeviationPercentage)
Altinkaynak Deviation: |3600 - 3480| / 3480 = 3.45% ✅ (≤ MaxDeviationPercentage)

Result:
  ⚠️ ProvidersAgree = false
  ✅ PreferredProvider = Harem (primary + valid)
  ✅ BestPrice = 3500 TL
  ⚠️ PriceDifference = 100 TL
```

#### Scenario C: Primary Fails, Fallback to Secondary

```
Harem: 3800 TL
Altinkaynak: 3500 TL
Difference: 300 TL (> MaxPriceDifferenceThreshold)
Historical Average: 3480 TL

Harem Deviation: 9.2% ❌ (> MaxDeviationPercentage)
Altinkaynak Deviation: 0.57% ✅ (≤ MaxDeviationPercentage)

Result:
  ⚠️ ProvidersAgree = false
  ✅ PreferredProvider = Altinkaynak (Harem rejected)
  ✅ BestPrice = 3500 TL
  ⚠️ PriceDifference = 300 TL
```

#### Scenario D: Both Sources Anomalous

```
Harem: 3800 TL (9.2% deviation ❌)
Altinkaynak: 4000 TL (15% deviation ❌)

Result:
  ❌ Error: ExchangeRateErrors.AnomalousPriceDetected
```

### 3. Single Provider Validation

#### Scenario E: Only Harem Available

```
Harem: 3500 TL
Altinkaynak: null
Historical Average: 3480 TL

Harem Deviation: 0.57% ✅

Result:
  ⚠️ ProvidersAgree = false (only one provider)
  ✅ PreferredProvider = Harem
  ✅ BestPrice = 3500 TL
  ⚠️ PriceDifference = null
```

#### Scenario F: Only Altinkaynak Available (Harem Down)

```
Harem: null
Altinkaynak: 3500 TL
Historical Average: 3480 TL

Altinkaynak Deviation: 0.57% ✅

Result:
  ⚠️ ProvidersAgree = false (fallback mode)
  ✅ PreferredProvider = Altinkaynak
  ✅ BestPrice = 3500 TL
  ⚠️ PriceDifference = null
```

### 4. No Data Available

#### Scenario G: Both Providers Stale/Missing

```
Harem: null
Altinkaynak: null

Result:
  ❌ Error: ExchangeRateErrors.RatesStale
```

## Frontend Integration

### Dashboard Display

The health check endpoint exposes both `PriceDifference` and `ProvidersAgree` fields in `CurrencyStatusDto`:

```typescript
export interface CurrencyStatusDto {
  hasData: boolean;
  lastDataReceived?: DateTimeOffset;
  isStale: boolean;
  buyingPrice?: number;
  sellingPrice?: number;
  errorMessage?: string;
  priceDifference?: number; // Price difference in TL (null if other provider unavailable)
  providersAgree?: boolean; // true if diff ≤ threshold, false otherwise, null if only one provider
}
```

### UI Behavior

- **Both providers available**:
  - Green message: "Fiyat Farkı: X.XX ₺" (if `providersAgree === true`)
  - Red message: "Fiyat Farkı: X.XX ₺" (if `providersAgree === false`)
- **One provider available**: Gray message: "Fiyat Farkı: Hesaplanamadı"
- **No providers**: No message shown (`hasData === false`)

## Performance Characteristics

- **Provider Queries**: Sequential (DbContext not thread-safe), 2 index seeks
- **Historical Average**: Single query, ~2400 rows (1 hour × 2 providers × 3 sec interval)
- **Index Usage**:
  - `(Provider, CurrencyCode, QueryDate)` - provider queries
  - `(CurrencyCode, QueryDate)` - historical average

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

| Error                                       | Cause                                      | Resolution                            |
| ------------------------------------------- | ------------------------------------------ | ------------------------------------- |
| `ExchangeRateErrors.RatesStale`             | No fresh data from any provider            | Check data ingestion pipeline         |
| `ExchangeRateErrors.AnomalousPriceDetected` | Both providers deviate from historical avg | Manual investigation required         |
| `ExchangeRateErrors.PriceDifferenceTooHigh` | Large price gap + no historical data       | Wait for more data or manual override |

### Error Response Structure

```csharp
Result.Failure<CurrencyValidationResult>(error)
    → Error.Code: "ExchangeRate.RatesStale"
    → Error.Description: "No fresh exchange rate data available"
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

### Unit Test Cases

1. ✅ Both providers agree (≤20 TL)
2. ✅ Providers disagree, primary valid
3. ✅ Providers disagree, secondary valid
4. ❌ Both providers anomalous
5. ✅ Only Harem available
6. ✅ Only Altinkaynak available
7. ❌ No data from any provider
8. ❌ Stale data (>15 min)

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
