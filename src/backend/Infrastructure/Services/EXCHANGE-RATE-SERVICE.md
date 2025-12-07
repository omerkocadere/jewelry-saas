# Exchange Rate Service Documentation

## Overview

`ExchangeRateService` is the **single source of truth** for all exchange rate validation logic in KuyumSmart. It implements multi-provider cross-validation with anomaly detection to ensure price reliability.

## Architecture

```
┌─────────────────────────────────────────────────────────────┐
│                    ExchangeRateService                       │
│                                                              │
│  ┌────────────────────────────────────────────────────┐    │
│  │  GetValidatedCurrencyRateAsync(CurrencyCode)       │    │
│  │                                                     │    │
│  │  1. Fetch latest rates from both providers         │    │
│  │  2. Cross-validate (price diff ≤ 20 TL)           │    │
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

## Validation Strategy

### 1. Data Freshness Check
- **Threshold**: 15 minutes (configurable via `MaxStaleMinutes`)
- **Current Override**: 30 days (temporary for development)
- Queries use optimized index: `(Provider, CurrencyCode, QueryDate DESC)`

### 2. Cross-Provider Validation (Both Sources Available)

#### Scenario A: Providers Agree
```
Harem: 3500 TL
Altinkaynak: 3510 TL
Difference: 10 TL (≤ 20 TL threshold)

Result:
  ✅ ProvidersAgree = true
  ✅ PreferredProvider = Harem (default primary)
  ✅ BestPrice = 3500 TL
```

#### Scenario B: Providers Disagree - Validate Against Historical Average
```
Harem: 3500 TL
Altinkaynak: 3600 TL
Difference: 100 TL (> 20 TL threshold)
Historical Average: 3480 TL

Harem Deviation: |3500 - 3480| / 3480 = 0.57% ✅ (≤ 5%)
Altinkaynak Deviation: |3600 - 3480| / 3480 = 3.45% ✅ (≤ 5%)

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
Difference: 300 TL (> 20 TL threshold)
Historical Average: 3480 TL

Harem Deviation: 9.2% ❌ (> 5%)
Altinkaynak Deviation: 0.57% ✅ (≤ 5%)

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

## Configuration Constants

```csharp
MaxPriceDifferenceThreshold = 20m;      // Maximum TL difference between providers
MaxDeviationPercentage = 5m;            // Maximum % deviation from historical average
MaxStaleMinutes = 15;                   // Data freshness threshold
HistoricalAverageHours = 1;             // Time window for historical average calculation
```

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
| Error | Cause | Resolution |
|-------|-------|------------|
| `ExchangeRateErrors.RatesStale` | No fresh data from any provider | Check data ingestion pipeline |
| `ExchangeRateErrors.AnomalousPriceDetected` | Both providers deviate from historical avg | Manual investigation required |
| `ExchangeRateErrors.PriceDifferenceTooHigh` | Large price gap + no historical data | Wait for more data or manual override |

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
