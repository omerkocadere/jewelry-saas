# Fixed Price / GramBased Pricing Mode — Implementation Reference

**Created**: March 20, 2026  
**Implemented**: March 21, 2026  
**Refined**: March 21, 2026  
**Status**: Implemented ✅

> **⚠️ Note:** Code snippets and API signatures in this document reflect the original design.
> The exchange rate layer has since been refactored to use **direct cross-rates** (e.g. `XAU_USD`)
> instead of the TRY-intermediary approach described here. References to `GetFiatTryRatesAsync`,
> `FiatTryRates`, `ConvertToDisplayCurrency`, and "TRY-equivalent sort key" are outdated.
> See `Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md` for the current architecture.

---

## TL;DR

Add a `PricingMode` enum (`GramBased` / `FixedCost`) and a `MetalType` enum (`Gold` / `Silver`)
to `Product`. In `FixedCost` mode, purity/weight/workmanship are nullable and **not stored**; the
user enters a fixed cost price **and explicitly selects a currency** (TRY, USD, or EUR) — the form
defaults to the tenant's preferred currency but the user can change it freely on both create and
update. Selling price is `FixedCost × (1 + ProfitMargin%)`, with FX conversion to the display
currency at query time. In `GramBased` mode, `MetalType` determines which spot rate is used
(`XAU_TRY` for gold, `XAG_TRY` for silver). `TenantCategorySettings` gains `DefaultPricingMode`
to pre-fill the form when a category is selected — the user can still override it per product.
No backward compatibility concerns — existing products default to `GramBased` with `MetalType = Gold`.

Price sort is **DB-level `ORDER BY CASE WHEN`** with live rate parameters: at query time, the
gold gram rate and FX rates (USD, EUR) are fetched, captured in local `decimal` variables, and
EF Core translates them as SQL `@parameters` inside a `CASE WHEN` expression. Both pricing modes
produce a TRY-equivalent sort key in the same SQL `ORDER BY`, so `OFFSET/FETCH` pagination stays
entirely in SQL Server. Non-price sorts remain the unchanged string-based `OrderBy` path.

---

## Phase 1: Domain & Database Schema

**Step 1** — Create `backend/Domain/Products/PricingMode.cs`

```csharp
namespace KuyumSmart.Domain.Products;

/// <summary>Determines how a product's selling price is calculated.</summary>
public enum PricingMode
{
    /// <summary>Price from metal weight × purity × metal spot rate. Works for any metal (gold, silver, etc.).
    /// Formula: (Workmanship + MetalFineness) × NetWeight × MetalRate × (1 + ProfitMargin%)</summary>
    GramBased = 0,

    /// <summary>Price from a fixed cost basis snapshotted at creation. No weight/purity fields.
    /// Formula: FixedCost × (1 + ProfitMargin%)</summary>
    FixedCost = 1,
}
```

---

**Step 1b** — Create `backend/Domain/Products/MetalType.cs`

```csharp
namespace KuyumSmart.Domain.Products;

/// <summary>The precious metal used in the product.
/// Determines which gram rate (gold vs. silver) is used in GramBased price calculation.</summary>
public enum MetalType
{
    /// <summary>Gold — uses <see cref="ExchangeRates.CurrencyCode.XAU_TRY"/> gram rate.</summary>
    Gold = 0,

    /// <summary>Silver — uses <see cref="ExchangeRates.CurrencyCode.XAG_TRY"/> gram rate.</summary>
    Silver = 1,
}
```

> The `Karat` enum was extended with silver ayar values (`Silver800`, `Silver835`, `Silver925`,
> `Silver999`). Cross-field validation in the command validators enforces that gold karats are only
> used with `MetalType.Gold` and silver ayar values only with `MetalType.Silver`.

---

**Step 2** — Modify `backend/Domain/Products/Product.cs`

- `Karat Purity` → `Karat? Purity` (nullable — not used in FixedCost mode)
- `decimal GrossWeight` → `decimal? GrossWeight` (nullable)
- `decimal NetWeight` → `decimal? NetWeight` (nullable)
- `decimal Workmanship` → `decimal? Workmanship` (nullable)
- Add `PricingMode PricingMode { get; set; } = PricingMode.GramBased`
- Add `MetalType MetalType { get; set; } = MetalType.Gold` — determines spot rate for `GramBased`
  products; gold uses `XAU_TRY`, silver uses `XAG_TRY`. Defaults to `Gold` for all existing products.
- Add `decimal? FixedCost { get; set; }` — user-entered **cost** price; selling price is derived via markup
- Add `DisplayCurrency? FixedCostCurrency { get; set; }` — the currency chosen by the user when
  entering the fixed price. Defaults to the tenant's preferred currency in the UI but can be set
  to TRY, USD, or EUR freely on both create and update operations.
- Update all XML doc comments accordingly

> **Naming note:** `FixedCost` is the **cost basis** (maliyet), not the final selling price.
> The UI label should read "Maliyet Fiyatı" to prevent user confusion.

---

**Step 3** — Modify `backend/Domain/TenantCategorySettings/TenantCategorySetting.cs`

- Add `PricingMode DefaultPricingMode { get; set; } = PricingMode.GramBased`
  (pre-fill hint only — not enforced server-side; document this in the OpenAPI description)

---

**Step 4** — Add errors to `backend/Domain/Products/ProductErrors.cs`

```csharp
public static readonly Error FixedCostRequired = Error.Validation(
    "Product.Pricing.FixedCostRequired",
    "Fixed price is required when pricing mode is FixedCost.");

public static readonly Error GramBasedFieldsRequired = Error.Validation(
    "Product.Pricing.GramBasedFieldsRequired",
    "Purity, gross weight, net weight, and workmanship are required when pricing mode is GramBased.");
```

Add corresponding localized messages to `AppTranslations.{tr|en|de}.json`:

- Key `"Product.Pricing.FixedCostRequired"` → e.g. `"Sabit fiyat modu için maliyet fiyatı zorunludur."`
- Key `"Product.Pricing.GramBasedFieldsRequired"` → e.g. `"Gram bazlı mod için saflık, ağırlık ve işçilik zorunludur."`

---

**Step 5** — Update EF configurations in `backend/Infrastructure/Data/Configurations/`

**`ProductConfiguration.cs`:**

```csharp
// Remove IsRequired() from these four — they were previously required:
builder.Property(p => p.Purity).HasConversion<int>().IsRequired(false);   // was .IsRequired()
builder.Property(p => p.GrossWeight).HasPrecision(9, 3).IsRequired(false); // was implicitly required
builder.Property(p => p.NetWeight).HasPrecision(9, 3).IsRequired(false);
builder.Property(p => p.Workmanship).HasPrecision(5, 3).IsRequired(false); // was .IsRequired()

// New columns:
builder.Property(p => p.PricingMode)
    .HasConversion<int>()
    .HasDefaultValue(PricingMode.GramBased)
    .IsRequired();

builder.Property(p => p.MetalType)
    .HasConversion<int>()
    .HasDefaultValue(MetalType.Gold)
    .IsRequired();

builder.Property(p => p.FixedCost)
    .HasPrecision(18, 2);  // nullable by default (no IsRequired)

builder.Property(p => p.FixedCostCurrency)
    .HasConversion<int>(); // nullable by default
```

> **Important:** `Purity.IsRequired()` and `Workmanship.IsRequired()` exist in the current
> `ProductConfiguration`. Both must be explicitly removed; simply adding `IsRequired(false)` is fine
> as EF Core honours the last call on the same property builder.

**`TenantCategorySettingsConfiguration.cs`:**

```csharp
builder.Property(tcs => tcs.DefaultPricingMode)
    .HasConversion<int>()
    .HasDefaultValue(PricingMode.GramBased)
    .IsRequired();
```

---

**Step 6** — Generate and apply migration

```bash
# From backend/Api
dotnet ef migrations add AddFixedPricingMode --project ../Infrastructure
dotnet ef database update --project ../Infrastructure
```

After generation, open the migration file and add a CHECK constraint in `Up()` to enforce the
mode invariant at the database layer:

```csharp
migrationBuilder.Sql(@"
    ALTER TABLE Products ADD CONSTRAINT CK_Products_PricingMode CHECK (
        (PricingMode = 0
            AND Purity IS NOT NULL
            AND GrossWeight IS NOT NULL
            AND NetWeight IS NOT NULL
            AND Workmanship IS NOT NULL
            AND FixedCost IS NULL
            AND FixedCostCurrency IS NULL)
        OR
        (PricingMode = 1
            AND FixedCost IS NOT NULL
            AND FixedCostCurrency IS NOT NULL
            AND Purity IS NULL
            AND GrossWeight IS NULL
            AND NetWeight IS NULL
            AND Workmanship IS NULL)
    );
");
```

Drop it in `Down()`:

```csharp
migrationBuilder.Sql("ALTER TABLE Products DROP CONSTRAINT CK_Products_PricingMode;");
```

This constraint acts as a safety net: any code path that fails to clear opposing-mode fields will
be caught at the DB layer rather than silently persisting bad data.

---

## Phase 2: Backend Application & Business Logic

**Step 7** — Update `backend/Application/Products/Common/ProductDto.cs`

- `Karat Purity` → `Karat? Purity`
- `decimal GrossWeight` → `decimal? GrossWeight`
- `decimal NetWeight` → `decimal? NetWeight`
- `decimal Workmanship` → `decimal? Workmanship`
- Add `MetalType MetalType { get; set; }` (defaults to `MetalType.Gold` for backward compatibility)
- Add `PricingMode PricingMode { get; set; }` (always serialized)
- Add `decimal? FixedCost { get; set; }` (confidential — null for public callers)
- Add `DisplayCurrency? FixedCostCurrency { get; set; }` (confidential — null for public callers)
- Rename `GoldRateDisplay` → `MetalRateDisplay` (`decimal?`); set to `null` for `FixedCost` products;
  for `GramBased` products set to the appropriate spot rate (gold rate for gold, silver rate for silver)
- Update all XML doc comments

---

**Step 7b** — Update `backend/Application/Products/Common/ProductSummaryDto.cs`

This DTO is used by `GetProductsQuery` (the authenticated product list). It is **not** covered by
Step 7 and must be updated separately:

- `Karat Purity` → `Karat? Purity`
- `decimal GrossWeight` → `decimal? GrossWeight`
- `decimal NetWeight` → `decimal? NetWeight`
- `decimal Workmanship` → `decimal? Workmanship`
- `decimal ProfitMargin` stays **non-nullable** (always present in authenticated list)
- Add `MetalType MetalType { get; set; }`
- Add `PricingMode PricingMode { get; set; }`
- Add `decimal? FixedCost { get; set; }` (not confidential in authenticated list — owner is viewing)
- Add `DisplayCurrency? FixedCostCurrency { get; set; }`

> `ProductSummaryDto.ProfitMargin` intentionally remains non-nullable because `GetProductsQuery`
> is an authenticated owner-only endpoint. The `decimal?` nullability on `ProductDto.ProfitMargin`
> exists only for the public `GetProductByShortCode` endpoint where it is stripped.

---

**Step 8** — Update `backend/Application/Products/Common/ProductEnrichment.cs`

**Add `CalculateFixedDisplayPrice`:**

```csharp
/// <summary>
/// Calculates the selling price for a FixedCost-mode product.
/// SellingPrice = FixedCost × (1 + profitMargin / 100), then converted to the display currency via TRY.
/// Returns (0, TRY) when the fiat rate is unavailable (consistent with CalculateDisplayPrice behaviour).
/// </summary>
public static (decimal Price, DisplayCurrency Currency) CalculateFixedDisplayPrice(
    decimal fixedCost,
    DisplayCurrency fixedCostCurrency,
    decimal profitMargin,
    DisplayCurrency displayCurrency,
    decimal? fixedCurrencyTryRate,
    decimal? displayCurrencyRate
)
{
    // fixedCurrencyTryRate is 1.0 when fixedCostCurrency == TRY
    if (fixedCurrencyTryRate is null or 0)
        return (0m, DisplayCurrency.TRY);

    var sellingPrice = fixedCost * (1 + profitMargin / 100m);
    var tryPrice = Math.Round(sellingPrice * fixedCurrencyTryRate.Value, 2);
    return ConvertToDisplayCurrency(tryPrice, displayCurrency, displayCurrencyRate);
}
```

**Add unified `CalculatePrice` entry point** to avoid scattered `if (PricingMode == FixedCost)`
branches across three query handlers:

```csharp
/// <summary>
/// Unified price calculation that branches on PricingMode and MetalType.
/// All three query handlers (GetProducts, GetById, GetByShortCode) call this single method.
/// Returns (0, TRY) when required data is missing.
/// </summary>
public static (decimal Price, DisplayCurrency Currency) CalculatePrice(
    PricingMode mode,
    MetalType metalType,
    // GramBased parameters
    decimal? workmanship, Karat? purity, decimal? netWeight,
    decimal? goldRate,
    decimal? silverRate,
    // FixedCost parameters
    decimal? fixedCost, DisplayCurrency? fixedCostCurrency, decimal? fixedCurrencyTryRate,
    // Shared
    decimal profitMargin,
    DisplayCurrency displayCurrency, decimal? displayCurrencyRate
) => mode switch
{
    PricingMode.FixedCost when fixedCost.HasValue && fixedCostCurrency.HasValue =>
        CalculateFixedDisplayPrice(
            fixedCost.Value, fixedCostCurrency.Value, profitMargin,
            displayCurrency, fixedCurrencyTryRate, displayCurrencyRate),

    PricingMode.GramBased when workmanship.HasValue && purity.HasValue && netWeight.HasValue =>
        CalculateDisplayPrice(
            workmanship.Value, purity.Value, netWeight.Value,
            metalType == MetalType.Gold ? goldRate : silverRate,
            profitMargin, displayCurrency, displayCurrencyRate),

    _ => (0m, DisplayCurrency.TRY)
};
```

---

**Step 9** — Update `backend/Application/Common/Interfaces/Services/IExchangeRateService.cs`
and `backend/Infrastructure/Services/ExchangeRate/ExchangeRateService.cs`

**Replace the single-currency method with a multi-currency version** to support mixed-currency
product lists (a page may contain products with `FixedCostCurrency = USD` and `= EUR`):

```csharp
// IExchangeRateService.cs
/// <summary>
/// Returns the TRY selling rate for each requested fiat currency.
/// Returns 1.0m for TRY entries. Returns null for a currency if the rate is unavailable.
/// </summary>
Task<Dictionary<DisplayCurrency, decimal?>> GetFiatTryRatesAsync(
    IEnumerable<DisplayCurrency> currencies,
    CancellationToken cancellationToken = default
);
```

Implementation logic:

- For each currency in `currencies.Distinct()`:
  - `TRY` → emit `1.0m`
  - `USD` → fetch USD_TRY selling price from exchange rate cache; null on failure
  - `EUR` → fetch EUR_TRY selling price; null on failure
- Returns a `Dictionary<DisplayCurrency, decimal?>` keyed by currency

Add a convenience extension in `backend/Application/Products/Common/ProductQueryExtensions.cs`
(alongside the existing `GetRatesForDisplayAsync`):

> **Silver addition:** `GetDisplayRatesAsync` was extended to return a 3-tuple
> `(Result<decimal> Gold, Result<decimal> Silver, decimal? CurrencyRate)`, adding the
> `XAG_TRY` silver gram rate alongside the existing gold and fiat rates. The convenience
> `GetRatesForDisplayAsync` extension method returns `(decimal? GoldRate, decimal? SilverRate, decimal? CurrencyRate)`.
> All three query handlers destructure this 3-tuple and pass `silverRate` through to `CalculatePrice`.

```csharp
/// <summary>
/// Fetches fiat TRY rates for all distinct FixedCostCurrency values present in a product set.
/// Returns an empty dictionary when no FixedCost products are in the set.
/// </summary>
public static async Task<Dictionary<DisplayCurrency, decimal?>> GetFiatRatesForFixedCostProductsAsync<T>(
    this IExchangeRateService service,
    IEnumerable<T> products,
    Func<T, DisplayCurrency?> getCurrency,
    CancellationToken ct)
{
    var currencies = products
        .Select(getCurrency)
        .Where(c => c.HasValue)
        .Select(c => c!.Value)
        .Distinct();

    return await service.GetFiatTryRatesAsync(currencies, ct);
}
```

---

**Step 10** — Update `backend/Application/Products/CreateProduct/CreateProductCommand.cs`

**Command record changes:**

- `Karat Purity` → `Karat? Purity`
- `decimal GrossWeight` → `decimal? GrossWeight`
- `decimal NetWeight` → `decimal? NetWeight`
- `decimal Workmanship` → `decimal? Workmanship`
- Add `MetalType MetalType { get; init; } = MetalType.Gold` — determines spot rate for GramBased products
- Add `PricingMode PricingMode { get; init; } = PricingMode.GramBased`
- Add `decimal? FixedCost { get; init; }`

**Handler changes:**

Before creating the product, fetch the tenant's preferred currency as a **fallback** (used when
the client omits `FixedCostCurrency`, e.g. legacy clients; the validator requires it for FixedCost
mode so this path is normally unreachable):

```csharp
var tenantCurrency = await context.Tenants
    .Where(t => t.Id == currentUser.TenantId!.Value)
    .Select(t => t.PreferredCurrency)
    .FirstOrDefaultAsync(cancellationToken);
```

After `request.Adapt<Product>()`, apply mode-specific field assignment:

```csharp
product.MetalType = request.MetalType;

if (request.PricingMode == PricingMode.FixedCost)
{
    // Use the currency chosen by the user; tenant default is a safety net only.
    product.FixedCostCurrency = request.FixedCostCurrency ?? tenantCurrency;

    // Explicitly null GramBased fields (Mapster may have mapped non-null defaults)
    product.Purity = null;
    product.GrossWeight = null;
    product.NetWeight = null;
    product.Workmanship = null;
}
else // GramBased
{
    // Explicitly null FixedCost fields
    product.FixedCost = null;
    product.FixedCostCurrency = null;
}
```

> `IExchangeRateService` is **not needed** in the command handlers — fiat rates are only used
> at query time for display price calculation.

---

**Step 11** — Update `backend/Application/Products/CreateProduct/CreateProductCommandValidator.cs`

```csharp
RuleFor(x => x.PricingMode).IsInEnum().WithName(localizer["PropertyName.PricingMode"]);

RuleFor(x => x.MetalType).IsInEnum().WithName(localizer["PropertyName.MetalType"]);

When(x => x.PricingMode == PricingMode.GramBased, () =>
{
    RuleFor(x => x.Purity)
        .NotNull()
        .IsInEnum()
        .WithName(localizer["PropertyName.Purity"]);
    RuleFor(x => x.GrossWeight).NotNull().GreaterThan(0);
    RuleFor(x => x.NetWeight).NotNull().GreaterThan(0);
    RuleFor(x => x.Workmanship).NotNull().GreaterThanOrEqualTo(0).LessThan(100);
});

// Cross-field: purity values must be consistent with the selected MetalType
When(x => x.PricingMode == PricingMode.GramBased && x.Purity.HasValue, () =>
{
    RuleFor(x => x.Purity!.Value)
        .Must((cmd, purity) => cmd.MetalType == MetalType.Gold
            ? purity is Karat.Karat8 or Karat.Karat10 or Karat.Karat14 or Karat.Karat18 or Karat.Karat22 or Karat.Karat24
            : purity is Karat.Silver800 or Karat.Silver835 or Karat.Silver925 or Karat.Silver999)
        .WithMessage(localizer["Validation.Purity.Invalid"])
        .WithName(localizer["PropertyName.Purity"]);
});

When(x => x.PricingMode == PricingMode.FixedCost, () =>
{
    RuleFor(x => x.FixedCost).NotNull().GreaterThan(0.01m);
    // Purity/GrossWeight/NetWeight/Workmanship must NOT have any rules here —
    // FluentValidation passes null through Must/GreaterThan by default (null-safe),
    // but IsInEnum() on a null nullable enum will throw.
});
```

> Remove the existing unconditional `PrecisionScale` and range rules for Workmanship/GrossWeight/
> NetWeight. The `When` blocks replace them entirely.

---

**Step 12** — Update `backend/Application/Products/UpdateProduct/UpdateProductCommand.cs`
and its validator _(mirrors Step 10–11)_

**Command record changes:** same nullable field changes as Step 10.

**Handler changes:**

Load tenant currency the same way as Step 10 (fallback only). After loading the product and verifying it exists,
apply the mode-transition clearing logic **before** mapping other fields:

```csharp
product.MetalType = request.MetalType;

if (request.PricingMode == PricingMode.FixedCost)
{
    // Always honour the currency chosen by the user.
    // Fall back to the existing saved currency (mode transition from GramBased),
    // and ultimately to the tenant default if both are absent.
    product.FixedCostCurrency = request.FixedCostCurrency
        ?? product.FixedCostCurrency
        ?? tenantCurrency;

    product.FixedCost = request.FixedCost;
    product.Purity = null;
    product.GrossWeight = null;
    product.NetWeight = null;
    product.Workmanship = null;
}
else // GramBased
{
    product.Purity = request.Purity!.Value;
    product.GrossWeight = request.GrossWeight!.Value;
    product.NetWeight = request.NetWeight!.Value;
    product.Workmanship = request.Workmanship!.Value;
    product.FixedCost = null;
    product.FixedCostCurrency = null;
}

product.PricingMode = request.PricingMode;
```

> `IExchangeRateService` is **not needed** in the update command handler either.
> The DB CHECK constraint from Step 6 acts as a final safety net — if this clearing logic is ever
> accidentally bypassed, the DB will reject the write.

**Validator changes:** same as Step 11.

---

**Step 13** — Update TenantCategorySettings application layer

**`TenantCategorySettings/Common/TenantCategorySettingDto.cs`:**

```csharp
public sealed record TenantCategorySettingDto
{
    public int CategoryId { get; init; }
    public decimal? ProfitMargin { get; init; }
    public PricingMode DefaultPricingMode { get; init; }   // NEW
}
```

**`UpdateTenantCategorySettings.cs`** (command record):

```csharp
public sealed record UpdateTenantCategorySettingCommand(
    int CategoryId,
    decimal ProfitMargin,
    PricingMode DefaultPricingMode)  // NEW
    : ICommand, ITenantScoped, ICacheInvalidating { ... }
```

Handler: set `existing.DefaultPricingMode = request.DefaultPricingMode` in both the
create-new and update-existing branches.

**Validator:**

```csharp
RuleFor(x => x.DefaultPricingMode).IsInEnum();
```

**`GetTenantCategorySettingsQuery`** uses `ProjectToListAsync<TenantCategorySettingDto>()`.
Mapster will auto-map `DefaultPricingMode` from the entity — no manual mapping config needed,
but verify the Mapster registration in `ProductsMappingConfig` or wherever entity mappings
are registered to confirm no explicit `Ignore` overrides this field.

---

**Step 14** — Update all query handlers returning `ProductDto` or `ProductSummaryDto`

### 14a — `GetProductsQuery`

**Price sort — DB-level `ORDER BY CASE WHEN` with live rate parameters**

GramBased (metal-gram equivalent) and FixedCost (monetary value in an arbitrary currency) cannot
be compared in a single SQL expression _unless_ live rates are available at query time. EF Core
translates local `decimal` variables captured in a LINQ expression tree as SQL `@parameters`,
enabling a fully typed `CASE WHEN` sort inside a single `ORDER BY … OFFSET/FETCH` query — no
in-memory loading, no separate pagination.

> **Why this works:** `goldParam` and `usdParam`/`eurParam` are captured local variables, not
> entity columns. EF Core lifts them into `ConstantExpression` nodes and emits them as `@p0`…`@pN`
> in the translated SQL. This is the same mechanism used by `Where(p => p.Name == localVar)`.

**Implementation — price sort branch in `GetProductsQuery`:**

```csharp
// goldRate + silverRate already fetched at top of handler via GetRatesForDisplayAsync() (3-tuple).
// Fail fast if gold rate is unavailable (goldRate is required for GramBased products).
if (!goldRate.HasValue)
    return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.GoldRateUnavailable);

// Fetch FX rates for FixedCost USD/EUR branches in one call.
var fxRates = await exchangeRateService.GetFiatTryRatesAsync(
    [DisplayCurrency.USD, DisplayCurrency.EUR], cancellationToken);

// Assign to local vars — EF Core translates these as SQL @parameters.
var goldParam   = goldRate.Value;
var silverParam = silverRate ?? 0m;  // silverRate may be null if XAG_TRY is unavailable; sort silver products last (0 key)
var usdParam    = fxRates.GetValueOrDefault(DisplayCurrency.USD) ?? 0m;
var eurParam    = fxRates.GetValueOrDefault(DisplayCurrency.EUR) ?? 0m;
// TRY has no FX conversion (rate = 1.0) — handled by the else branch.

// Ternary chain → EF Core emits CASE WHEN SQL. Switch expressions (CS8514) not allowed
// in expression trees — flat ternaries required.
// NULL propagation: GramBased products always have non-null Workmanship/NetWeight (CHECK constraint);
// FixedCost products always have non-null FixedCost. Branch NULLs are architecturally impossible.
// Any data-corruption NULL sorts last in DESC, first in ASC — acceptable.
// EXHAUSTIVENESS: DisplayCurrency currently has TRY/USD/EUR only. The else branch = TRY (rate 1).
// Adding a new currency requires adding a new ternary step here AND in GetFiatTryRatesAsync.
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
query = descending
    ? filteredQuery.OrderByDescending(p =>
        p.PricingMode == PricingMode.GramBased
            ? (p.Workmanship + (
                p.Purity == Karat.Karat8    ? KaratFineness.Karat8Fineness
                : p.Purity == Karat.Karat10   ? KaratFineness.Karat10Fineness
                : p.Purity == Karat.Karat14   ? KaratFineness.Karat14Fineness
                : p.Purity == Karat.Karat18   ? KaratFineness.Karat18Fineness
                : p.Purity == Karat.Karat22   ? KaratFineness.Karat22Fineness
                : p.Purity == Karat.Karat24   ? KaratFineness.Karat24Fineness
                : p.Purity == Karat.Silver800  ? KaratFineness.Silver800Fineness
                : p.Purity == Karat.Silver835  ? KaratFineness.Silver835Fineness
                : p.Purity == Karat.Silver925  ? KaratFineness.Silver925Fineness
                : KaratFineness.Silver999Fineness
              )) * p.NetWeight * (p.MetalType == MetalType.Gold ? goldParam : silverParam) * (1 + p.ProfitMargin / 100m)
            : p.FixedCostCurrency == DisplayCurrency.USD
                ? p.FixedCost * usdParam * (1 + p.ProfitMargin / 100m)
                : p.FixedCostCurrency == DisplayCurrency.EUR
                    ? p.FixedCost * eurParam * (1 + p.ProfitMargin / 100m)
                    : p.FixedCost * (1 + p.ProfitMargin / 100m))   // TRY — rate = 1
    : filteredQuery.OrderBy(p =>
        p.PricingMode == PricingMode.GramBased
            ? (p.Workmanship + (
                p.Purity == Karat.Karat8    ? KaratFineness.Karat8Fineness
                : p.Purity == Karat.Karat10   ? KaratFineness.Karat10Fineness
                : p.Purity == Karat.Karat14   ? KaratFineness.Karat14Fineness
                : p.Purity == Karat.Karat18   ? KaratFineness.Karat18Fineness
                : p.Purity == Karat.Karat22   ? KaratFineness.Karat22Fineness
                : p.Purity == Karat.Karat24   ? KaratFineness.Karat24Fineness
                : p.Purity == Karat.Silver800  ? KaratFineness.Silver800Fineness
                : p.Purity == Karat.Silver835  ? KaratFineness.Silver835Fineness
                : p.Purity == Karat.Silver925  ? KaratFineness.Silver925Fineness
                : KaratFineness.Silver999Fineness
              )) * p.NetWeight * (p.MetalType == MetalType.Gold ? goldParam : silverParam) * (1 + p.ProfitMargin / 100m)
            : p.FixedCostCurrency == DisplayCurrency.USD
                ? p.FixedCost * usdParam * (1 + p.ProfitMargin / 100m)
                : p.FixedCostCurrency == DisplayCurrency.EUR
                    ? p.FixedCost * eurParam * (1 + p.ProfitMargin / 100m)
                    : p.FixedCost * (1 + p.ProfitMargin / 100m));  // TRY — rate = 1
#pragma warning restore S3358
```

After the price sort branch, flow continues with the existing `ProjectToPagedAsync` call — pagination
remains at DB level (`OFFSET/FETCH`). The non-price `else` branch keeps the unchanged string-based
Dynamic LINQ `OrderBy(orderByClause)` path.

> **No schema change required.** `Purity_Fineness` as a persisted computed column was considered
> and rejected: the existing inline ternary chain already handles karat lookup in SQL (proven by
> the pre-FixedCost sort expression), adds no migration risk, and avoids mapping complexity.
> A `GoldPrice` service separate from `IExchangeRateService` was also rejected — `goldRate` and
> `silverRate` are already fetched at the top of the handler via `GetRatesForDisplayAsync` (3-tuple).
> `GetFiatTryRatesAsync` is a new method on the existing `IExchangeRateService`.

**Enrichment loop rewrite** (current loop is a compile error after nullable changes in `ProductSummaryDto`):

Before the enrichment loop, fetch fiat rates for any FixedCost products in the result set:

```csharp
var (goldRate, silverRate, currencyRate) = await exchangeRateService.GetRatesForDisplayAsync(
    displayCurrency, logger, cancellationToken);
...
var fiatRates = await exchangeRateService.GetFiatRatesForFixedCostProductsAsync(
    paginatedProducts.Items,
    dto => dto.PricingMode == PricingMode.FixedCost ? dto.FixedCostCurrency : null,
    cancellationToken
);

foreach (var dto in paginatedProducts.Items)
{
    var fixedCurrencyRate = dto.FixedCostCurrency.HasValue
        ? fiatRates.GetValueOrDefault(dto.FixedCostCurrency.Value)
        : null;

    (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(
        dto.PricingMode,
        dto.MetalType, dto.Workmanship, dto.Purity, dto.NetWeight,
        goldRate, silverRate,
        dto.FixedCost, dto.FixedCostCurrency, fixedCurrencyRate,
        dto.ProfitMargin, displayCurrency, currencyRate
    );

    // ... rest of loop unchanged (CategoryName, MainImage)
}
```

### 14b — `GetProductByIdQuery`

After `ProjectToType<ProductDto>()`, replace the direct `CalculateDisplayPrice` call:

```csharp
var (goldRate, silverRate, currencyRate) = await exchangeRateService.GetRatesForDisplayAsync(
    displayCurrency, logger, cancellationToken);

decimal? fixedCurrencyRate = null;
if (product.PricingMode == PricingMode.FixedCost && product.FixedCostCurrency.HasValue)
{
    var fiatRates = await exchangeRateService.GetFiatTryRatesAsync(
        [product.FixedCostCurrency.Value], cancellationToken);
    fixedCurrencyRate = fiatRates.GetValueOrDefault(product.FixedCostCurrency.Value);
}

(product.Price, product.CurrencyCode) = ProductEnrichment.CalculatePrice(
    product.PricingMode,
    product.MetalType, product.Workmanship, product.Purity, product.NetWeight,
    goldRate, silverRate,
    product.FixedCost, product.FixedCostCurrency, fixedCurrencyRate,
    product.ProfitMargin ?? 0, displayCurrency, currencyRate
);

// MetalRateDisplay: set to the appropriate spot rate for GramBased products
product.MetalRateDisplay = product.PricingMode == PricingMode.GramBased
    ? (product.MetalType == MetalType.Gold ? goldRate : silverRate)
    : null;
```

All confidential fields (`ProfitMargin`, `FixedCost`, `FixedCostCurrency`) are populated via
Mapster projection — no manual stripping needed (authenticated endpoint).

### 14c — `GetProductByShortCodeQuery`

After the DTO is assembled, **never assign** `ProfitMargin`, `FixedCost`, `FixedCostCurrency`
regardless of `isOwner`. These are absent by design (structural absence). Remove any
`isOwner`-gated assignment for pricing fields.

For price calculation, fetch fiat rate conditionally:

```csharp
var (goldRate, silverRate, currencyRate) = await exchangeRateService.GetRatesForDisplayAsync(
    displayCurrency, logger, cancellationToken);

decimal? fixedCurrencyRate = null;
if (product.PricingMode == PricingMode.FixedCost && product.FixedCostCurrency.HasValue)
{
    var fiatRates = await exchangeRateService.GetFiatTryRatesAsync(
        [product.FixedCostCurrency.Value], cancellationToken);
    fixedCurrencyRate = fiatRates.GetValueOrDefault(product.FixedCostCurrency.Value);
}

(dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(
    product.PricingMode,
    product.MetalType, product.Workmanship, product.Purity, product.NetWeight,
    goldRate, silverRate,
    product.FixedCost, product.FixedCostCurrency, fixedCurrencyRate,
    profitMargin: 0m,   // ProfitMargin is never revealed; use 0 so selling price == cost display
    displayCurrency, currencyRate
);

dto.MetalRateDisplay = product.PricingMode == PricingMode.GramBased
    ? (product.MetalType == MetalType.Gold ? goldRate : silverRate)
    : null;
```

> Note: Using `profitMargin: 0` for public short-code display is the safe default that avoids
> leaking the markup.

---

## Phase 3: Frontend

**Step 15** — Regenerate NSwag client (run in separate terminals — see NSWAG-SETUP.md)

```powershell
# Terminal 1
cd backend/Api && dotnet run

# Terminal 2
cd angular && npm run nswag
```

---

**Step 15b** — Audit the generated NSwag `PricingMode` type before writing any frontend code

After regeneration, open `angular/src/app/core/api/api-client.ts` and verify:

1. **`PricingMode` shape**: Is it a `string` union (`"GramBased" | "FixedCost"`), a TS `const enum`,
   or a numeric literal union (`0 | 1`)? This affects `SelectButton` option values and `buildFormData`
   serialization.
2. **`ProductDto.pricingMode` field**: Exists and has the `PricingMode` type.
3. **`ProductDto.metalType` field**: Exists and has the `MetalType` type.
4. **`ProductDto.fixedCost`**: `number | null` or `number | undefined`.
5. **`ProductDto.metalRateDisplay`**: Renamed from `goldRateDisplay` in the backend — verify.
6. **`ProductSummaryDto`**: Has `pricingMode`, `metalType`, `fixedCost`, `fixedCostCurrency`.
7. **`TenantCategorySettingDto.defaultPricingMode`**: Present.

> If the backend uses `System.Text.Json` without `[JsonConverter(typeof(JsonStringEnumConverter))]`
> on `PricingMode`, the wire format is numeric (0/1) and NSwag generates a numeric TS union.
> If `JsonStringEnumConverter` is configured globally (check `Program.cs` JSON options),
> the wire format is string and NSwag generates a string union. The `buildFormData` enum serialization
> in Step 16 depends on this.

---

**Step 16** — Update `angular/src/app/features/products/product-form-dialog/product-form-dialog.ts`

**Add form controls:**

```ts
// Inside the reactive form group definition
metalType:   new FormControl<MetalType>(MetalType.Gold, { nonNullable: true }),
pricingMode: new FormControl<PricingMode>(PricingMode.GramBased, { nonNullable: true }),
fixedCost:  new FormControl<number | null>(null),
```

**`isFixedCostMode` signal — must be reactive (use `toSignal`, NOT raw `.value`):**

```ts
private readonly pricingModeValue = toSignal(
  this.productForm.controls.pricingMode.valueChanges,
  { initialValue: PricingMode.GramBased }
);
readonly isFixedCostMode = computed(
  () => this.pricingModeValue() === PricingMode.FixedCost
);
```

> **Note:** Use `isFixedCostMode` consistently throughout the component and template.

**`tenantCurrency` — inject session directly, avoid redundant computed wrapper:**

```ts
// Use session.tenantCurrency() directly in the template — no computed wrapper needed
protected readonly session = inject(SessionStore);
```

**`setupFormStateEffects()` — conditional validator toggle:**

```ts
effect(() => {
  const fixedCost = this.productForm.controls.fixedCost;
  if (this.isFixedCostMode()) {
    fixedCost.setValidators([Validators.required, Validators.min(0.01)]);
    this.productForm.controls.purity.clearValidators();
    this.productForm.controls.grossWeight.clearValidators();
    this.productForm.controls.netWeight.clearValidators();
    this.productForm.controls.workmanship.clearValidators();
  } else {
    fixedCost.clearValidators();
    // restore GramBased validators
  }
  untracked(() => {
    fixedCost.updateValueAndValidity({ emitEvent: false });
    // updateValueAndValidity on other controls too
  });
});
```

**`setupCostWorkmanshipSync()` — gate for FixedCost mode:**

The existing `computedCost` stream must short-circuit when in FixedCost mode to prevent
invisible form mutations on hidden controls:

```ts
// In computedCost (or wherever setupCostWorkmanshipSync derives the cost value):
if (this.isFixedCostMode()) return null;
// ... existing GramBased computation
```

**`setupAutoFillEffects()` — add pricingMode auto-fill with edit-mode guard:**

```ts
// Inside the categoryId change handler, AFTER the existing profitMargin auto-fill:
if (!this.isEditMode()) {
  const defaultPricingMode = setting?.defaultPricingMode ?? PricingMode.GramBased;
  this.productForm.controls.pricingMode.setValue(defaultPricingMode);
}
```

**`resetForm()` — include new controls:**

```ts
this.productForm.reset({
  state: ProductState.Draft,
  isPublic: false,
  metalType: MetalType.Gold, // ADD
  pricingMode: PricingMode.GramBased, // ADD
  fixedCost: null, // ADD
});
```

**`patchFormFromProduct()` — patch new fields on edit load:**

```ts
this.productForm.patchValue({
  metalType: product.metalType,
  pricingMode: product.pricingMode,
  fixedCost: product.fixedCost ?? null,
  // ... existing fields
});
```

**`buildFormData()` — serialize `pricingMode` and `metalType` as their numeric backing values:**

Backend uses `[FromForm]` int enum binding. Inspect the NSwag-generated `PricingMode` and `MetalType`
types (Step 15b) to determine whether they are string unions or numeric unions, then:

```ts
// If PricingMode is a string union ("GramBased" | "FixedCost"):
const PRICING_MODE_VALUES: Record<PricingMode, number> = {
  GramBased: 0,
  FixedCost: 1,
};
formData.append("pricingMode", String(PRICING_MODE_VALUES[pricingMode]));

// If PricingMode is already numeric (0 | 1) — simpler:
formData.append("pricingMode", String(pricingMode));
formData.append("metalType", String(metalType));
```

Mode-conditional field appending:

```ts
if (this.isFixedCostMode()) {
  formData.append("fixedCost", String(this.productForm.value.fixedCost));
  // Do NOT append purity, grossWeight, netWeight, workmanship
} else {
  // Existing GramBased mode field appends
  // Do NOT append fixedCost
}
```

---

**Step 17** — Update `angular/src/app/features/products/product-form-dialog/product-form-dialog.html`

- Add PrimeNG `SelectButton` near the top of the form for pricing mode:

  ```html
  <p-select-button
    [options]="pricingModeOptions"
    formControlName="pricingMode"
    optionLabel="label"
    optionValue="value"
  />
  ```

  Define `pricingModeOptions` in the component with localized labels.

- Add an informational message when switching to FixedCost mode (to prevent user confusion about
  hidden fields):

  ```html
  @if (isFixedCostMode()) {
  <p class="text-sm text-surface-500">{{ 'Product.PricingMode.FixedCostInfo' | translate }}</p>
  }
  ```

- Wrap the karat/weight/workmanship/cost block:

  ```html
  @if (!isFixedCostMode()) {
  <!-- existing purity, grossWeight, netWeight, workmanship fields, and metalType selector -->
  }
  ```

- Add FixedCost input block:

  ```html
  @if (isFixedCostMode()) {
  <div>
    <p-input-number
      formControlName="fixedCost"
      [prefix]="session.tenantCurrency() + ' '"
      [minFractionDigits]="2"
      [maxFractionDigits]="2"
      [min]="0.01"
      appInputNumberLocale
    />
    <app-field-errors for="fixedCost" [label]="'Product.FixedCost' | translate" />
  </div>

  <!-- Formula preview panel -->
  <div class="formula-panel">{{ 'Product.FixedCostFormula' | translate }}</div>
  }
  ```

  > `appInputNumberLocale` (the existing `InputNumberLocaleDirective`) must be applied to sync
  > the locale with the selected app language — same as every other InputNumber in this form.

- Hide metal rate display row for FixedCost mode:
  ```html
  @if (!isFixedCostMode()) {
  <!-- metal rate display row -->
  }
  ```

---

**Step 18** — Update `angular/src/app/features/products/product-detail/product-detail.ts` + `.html`

In the `productDetails` computed property, filter rows based on `pricingMode`, **not** on
whether the value is null (null-check is fragile — a GramBased product with a temporarily
unavailable rate would accidentally hide its row too):

```ts
// Exclude GramBased mode-only rows for FixedCost products
const isFixedCost = p.pricingMode === PricingMode.FixedCost;

const details = [
  // Always shown:
  { label: "Product.Code", value: p.code },
  { label: "Product.Category", value: p.categoryName },
  { label: "Product.Price", value: formatPrice(p.price, p.currencyCode) },

  // GramBased only:
  ...(!isFixedCost
    ? [
        { label: "Product.Purity", value: karatLabel(p.purity) },
        { label: "Product.GrossWeight", value: p.grossWeight },
        { label: "Product.NetWeight", value: p.netWeight },
        { label: "Product.Workmanship", value: p.workmanship },
        { label: "Product.MetalRate", value: p.metalRateDisplay },
      ]
    : []),
];
```

---

**Step 19** — Update TenantCategorySettings Angular UI component

Locate the component by searching `TenantCategorySettingDto`. The update must:

1. **Placement:** Add `DefaultPricingMode` as a `SelectButton` column in the existing category
   settings table/form — same row as `ProfitMargin`.

2. **Save behaviour:** Reuse the existing `UpdateTenantCategorySettingCommand` (updated in Step 13)
   — do not create a separate endpoint. The save action must include both `profitMargin` and
   `defaultPricingMode` in the same request.

3. **Error handling:** Wrap the save call with the existing `MessageHelper` pattern used elsewhere
   in the component for success/error feedback.

4. **Lookup cache:** After a successful save, call `this.lookup.refresh()` (or the equivalent
   cache invalidation method used by similar commands) to ensure `TenantCategorySettings` cache
   is updated — `UpdateTenantCategorySettingCommand` implements `ICacheInvalidating` which handles
   this server-side, but the frontend lookup signal must be refreshed.

5. **Options:** Define `pricingModeOptions` with the same i18n keys used in Step 17.

---

**Step 20** — Update `angular/src/app/features/products/product-list/product-list.ts` + `.html`

The product list table currently has a `Purity` (karat) column. For FixedCost products,
`purity` is `null`. Add a display fallback:

```ts
// In the karat display pipe or inline:
karatLabel(purity: Karat | null | undefined): string {
  if (purity == null) return '—';  // em dash for "not applicable"
  return KARAT_OPTIONS.find(k => k.value === purity)?.label ?? String(purity);
}
```

In the template, the Purity column cell should render `—` for FixedCost products rather than
`"null"` or `"0"`.

> Sorting by purity column when FixedCost products exist: FixedCost products with `purity = null`
> will sort before GramBased products in ascending purity sort (SQL NULLs-first). This is
> acceptable; document this as by-design in a template comment.

**Fixed Cost column in the product list table** — A dedicated "Maliyet" / "Cost" column sits
between the Net Weight and Price columns. It shows the DB-stored cost basis in the currency it was
entered (e.g., $300), using the `appCurrency` pipe with `product.fixedCostCurrency`. GramBased
products display an em dash (`—`). The Price column remains unchanged: it always shows the
FX-converted selling price in the tenant's display currency (`product.price | appCurrency: product.currencyCode`).

```html
<!-- Fixed Cost column header -->
<th scope="col">{{ t('productList.columnFixedCost') }}</th>

<!-- Fixed Cost column cell -->
<td class="whitespace-nowrap">
  @if (product.pricingMode === 'FixedCost' && product.fixedCost != null) { {{ product.fixedCost | appCurrency:
  $any(product.fixedCostCurrency) }} } @else {
  <span class="text-surface-400">—</span>
  }
</td>
```

`$any()` is used to cast `fixedCostCurrency` (NSwag nullable enum artifact `FixedCostCurrency2`)
to satisfy the `appCurrency` pipe's `string | null` parameter. i18n keys:
`productList.columnFixedCost` → TR: "Maliyet" / EN: "Cost" / DE: "Einstandspreis".

---

**Step 21** — Add i18n translation keys

Add to `AppTranslations.tr.json`, `AppTranslations.en.json`, and `AppTranslations.de.json`:

| Key                                         | TR                                                                    | EN                                                                       | DE                                                                                    |
| ------------------------------------------- | --------------------------------------------------------------------- | ------------------------------------------------------------------------ | ------------------------------------------------------------------------------------- |
| `Product.PricingMode.GramBased`             | Gram Bazlı                                                            | Weight-Based                                                             | Gewichtsbasiert                                                                       |
| `Product.PricingMode.FixedCost`             | Sabit Maliyet                                                         | Fixed Cost                                                               | Fester Preis                                                                          |
| `Product.PricingMode.FixedCostInfo`         | Sabit maliyet modunda karat, ağırlık ve işçilik alanları kaydedilmez. | In fixed cost mode, karat, weight, and workmanship fields are not saved. | Im Festpreismodus werden Karat-, Gewichts- und Verarbeitungsfelder nicht gespeichert. |
| `Product.FixedCost`                         | Maliyet Fiyatı                                                        | Cost Price                                                               | Basispreis                                                                            |
| `Product.FixedCostFormula`                  | Maliyet × (1 + Kâr%) = Satış Fiyatı                                   | Cost × (1 + Margin%) = Selling Price                                     | Kosten × (1 + Marge%) = Verkaufspreis                                                 |
| `Product.Pricing.FixedCostRequired`         | Sabit maliyet modu için maliyet fiyatı zorunludur.                    | Fixed cost price is required in fixed cost mode.                         | Im Festkosten-Modus ist der Basispreis erforderlich.                                  |
| `Product.Pricing.GramBasedFieldsRequired`   | Gram bazlı mod için saflık, ağırlık ve işçilik zorunludur.            | Purity, weight, and workmanship are required in weight-based mode.       | Im Gewichtsbasiert-Modus sind Reinheit, Gewicht und Verarbeitung erforderlich.        |
| `Product.MetalType.Gold`                    | Altın                                                                 | Gold                                                                     | Gold                                                                                  |
| `Product.MetalType.Silver`                  | Gümüş                                                                 | Silver                                                                   | Silber                                                                                |
| `TenantCategorySettings.DefaultPricingMode` | Varsayılan Fiyatlandırma                                              | Default Pricing                                                          | Standard-Preisgestaltung                                                              |

---

## Relevant Files

### Backend

| File                                                                                                                    | Change                                                                                                 |
| ----------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| `backend/Domain/Products/PricingMode.cs`                                                                                | **NEW**                                                                                                |
| `backend/Domain/Products/MetalType.cs`                                                                                  | **NEW** — `Gold = 0`, `Silver = 1`                                                                     |
| `backend/Domain/Products/Karat.cs`                                                                                      | Silver fineness constants added (`Silver800`, `Silver835`, `Silver925`, `Silver999`)                   |
| `backend/Domain/Products/Product.cs`                                                                                    | Nullable fields + 3 new pricing fields (`PricingMode`, `MetalType`, `FixedCost`, `FixedCostCurrency`)  |
| `backend/Domain/Products/ProductErrors.cs`                                                                              | 2 new errors (`GramBasedFieldsRequired`, `FixedCostRequired`)                                          |
| `backend/Domain/TenantCategorySettings/TenantCategorySetting.cs`                                                        | DefaultPricingMode                                                                                     |
| `backend/Infrastructure/Data/Configurations/ProductConfiguration.cs`                                                    | Remove IsRequired + add 3 new columns (PricingMode, MetalType, FixedCost/Currency)                     |
| `backend/Infrastructure/Data/Configurations/ExchangeRateConfiguration.cs`                                               | Removed dead `(CurrencyCode, QueryDate)` index; added `IncludeProperties(BuyingPrice)` covering column |
| `backend/Infrastructure/Data/Configurations/TenantCategorySettingsConfiguration.cs`                                     | DefaultPricingMode                                                                                     |
| `backend/Application/Products/Common/ProductDto.cs`                                                                     | Nullable fields + `MetalType` field + `MetalRateDisplay` (renamed from `GoldRateDisplay`)              |
| `backend/Application/Products/Common/ProductSummaryDto.cs`                                                              | Nullable fields + `MetalType` field + pricing fields (**previously missing from plan**)                |
| `backend/Domain/Products/FixedCostInfo.cs`                                                                              | **NEW** — value object pairing `decimal Cost` + `DisplayCurrency Currency`                             |
| `backend/Application/Products/Common/PriceCalculationContext.cs`                                                        | **NEW** — immutable rate snapshot for `CalculatePrice`; built once per query, shared across loop       |
| `backend/Application/Products/Common/ProductEnrichment.cs`                                                              | `CalculateFixedDisplayPrice` + `CalculatePrice` unified 8-parameter method (was 13-param in design)    |
| `backend/Application/Products/Common/ProductQueryExtensions.cs`                                                         | `GetFiatRatesForFixedCostProductsAsync` helper                                                         |
| `backend/Application/Common/Interfaces/Services/IExchangeRateService.cs`                                                | `GetFiatTryRatesAsync` + `GetValidatedCurrencyRateAsync` renamed to `GetExchangeRateValidationAsync`   |
| `backend/Infrastructure/Services/ExchangeRate/ExchangeRateService.cs`                                                   | Implement `GetFiatTryRatesAsync`                                                                       |
| `backend/Application/Products/CreateProduct/CreateProductCommand.cs` + Validator                                        | Nullable fields + FixedCost logic                                                                      |
| `backend/Application/Products/UpdateProduct/UpdateProductCommand.cs` + Validator                                        | Same + mode-transition clearing                                                                        |
| `backend/Application/Products/GetProducts/GetProductsQuery.cs`                                                          | Sort expression + enrichment rewrite                                                                   |
| `backend/Application/Products/GetById/GetProductByIdQuery.cs`                                                           | PricingMode branch for price calculation                                                               |
| `backend/Application/Products/GetByShortCode/GetProductByShortCodeQuery.cs`                                             | PricingMode branch; structural absence of confidential fields                                          |
| `backend/Application/TenantCategorySettings/Common/TenantCategorySettingDto.cs`                                         | DefaultPricingMode                                                                                     |
| `backend/Application/TenantCategorySettings/UpdateTenantCategorySetting/UpdateTenantCategorySettings.cs`                | DefaultPricingMode                                                                                     |
| `backend/Application/TenantCategorySettings/UpdateTenantCategorySetting/UpdateTenantCategorySettingCommandValidator.cs` | IsInEnum                                                                                               |

### Frontend

| File                                                                             | Change                                                 |
| -------------------------------------------------------------------------------- | ------------------------------------------------------ |
| `angular/src/app/core/api/api-client.ts`                                         | Regenerated — do not edit manually                     |
| `angular/src/app/features/products/product-form-dialog/product-form-dialog.ts`   | Major: new controls, signal, validators, buildFormData |
| `angular/src/app/features/products/product-form-dialog/product-form-dialog.html` | SelectButton, conditional fields, formula panel        |
| `angular/src/app/features/products/product-detail/product-detail.ts`             | Computed details filtered by pricingMode               |
| `angular/src/app/features/products/product-detail/product-detail.html`           | Conditional rows                                       |
| `angular/src/app/features/products/product-list/product-list.ts`                 | Karat null display fallback                            |
| TenantCategorySettings component (`search TenantCategorySettingDto`)             | DefaultPricingMode toggle                              |
| `angular/src/assets/i18n/AppTranslations.tr.json`                                | New keys (Step 21)                                     |
| `angular/src/assets/i18n/AppTranslations.en.json`                                | New keys (Step 21)                                     |
| `angular/src/assets/i18n/AppTranslations.de.json`                                | New keys (Step 21)                                     |

---

## Post-Implementation Refinements

After the initial implementation, three targeted refactorings were applied to improve type safety,
readability, and query performance. None of these changes alter behaviour or the API contract.

---

### Refinement 1 — `FixedCostInfo` Value Object

**Problem:** `Product.FixedCost` (`decimal?`) and `Product.FixedCostCurrency` (`DisplayCurrency?`) are
logically coupled — a monetary amount is meaningless without its currency — but stored as independent
nullable properties. Command handlers assigned them separately, risking inconsistent state (cost set,
currency null, or vice versa).

**Solution:** Added `backend/Domain/Products/FixedCostInfo.cs`:

```csharp
namespace KuyumSmart.Domain.Products;

/// <summary>A monetary amount paired with its currency. Enforces the invariant that
/// a fixed cost cannot exist without both a value and a currency.</summary>
public sealed record FixedCostInfo(decimal Cost, DisplayCurrency Currency);
```

Added a **computed property** on `Product`:

```csharp
/// <summary>Convenience accessor that combines FixedCost + FixedCostCurrency into a single
/// value object. Backed by the existing DB columns — no schema change required.</summary>
[NotMapped]
public FixedCostInfo? FixedCostInfo
{
    get => FixedCost.HasValue && FixedCostCurrency.HasValue
        ? new(FixedCost.Value, FixedCostCurrency.Value)
        : null;
    set { FixedCost = value?.Cost; FixedCostCurrency = value?.Currency; }
}
```

- `builder.Ignore(p => p.FixedCostInfo)` added to `ProductConfiguration.cs`
- `Product.FixedCost` and `Product.FixedCostCurrency` columns are **unchanged** — no migration needed
- Command handlers now write `product.FixedCostInfo = new FixedCostInfo(cost, currency)` or `= null`
- DTOs (`ProductDto`, `ProductSummaryDto`) have an `internal [JsonIgnore] FixedCostInfo? FixedCostInfo`
  computed getter so query handlers can pass it to `CalculatePrice` without raw nullable access

---

### Refinement 2 — `PriceCalculationContext` Parameter Object

**Problem:** `ProductEnrichment.CalculatePrice` had 13 parameters (per the design above in Step 8).
Query handlers built the same rate variables for every loop iteration — `goldRate`, `silverRate`,
`currencyRate`, `fxRates` — but passed them as individual scalars, making the call sites verbose
and the method hard to extend.

**Solution:** Added `backend/Application/Products/Common/PriceCalculationContext.cs`:

```csharp
namespace KuyumSmart.Application.Products.Common;

/// <summary>Immutable snapshot of all exchange rates needed for price calculation.
/// Built once per query and reused across all products in the result set.</summary>
public sealed record PriceCalculationContext(
    decimal? GoldRate,
    decimal? SilverRate,
    decimal? DisplayCurrencyRate,
    DisplayCurrency DisplayCurrency,
    IReadOnlyDictionary<DisplayCurrency, decimal?> FxRates
);
```

Refactored `CalculatePrice` from 13 parameters down to 8:

```csharp
/// <summary>Unified price calculation. Branches on PricingMode and MetalType.
/// FixedCost currency-to-TRY lookup is done internally using ctx.FxRates.</summary>
public static (decimal Price, DisplayCurrency Currency) CalculatePrice(
    PricingMode mode,
    MetalType metalType,
    decimal? workmanship,
    Karat? purity,
    decimal? netWeight,
    decimal profitMargin,
    FixedCostInfo? fixedCostInfo,   // replaces: fixedCost, fixedCostCurrency, fixedCurrencyTryRate
    PriceCalculationContext ctx   // replaces: goldRate, silverRate, displayCurrencyRate, displayCurrency
)
```

Query handler call sites (all three handlers):

```csharp
// Build ONCE before the loop / before the call
var priceCtx = new PriceCalculationContext(goldRate, silverRate, currencyRate, displayCurrency, fxRates);

// Call site — 8 parameters instead of 13
(dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(
    dto.PricingMode, dto.MetalType, dto.Workmanship, dto.Purity, dto.NetWeight,
    dto.ProfitMargin, dto.FixedCostInfo, priceCtx
);
```

---

### Refinement 3 — `GetExchangeRateValidationAsync` Rename

**Problem:** `IExchangeRateService.GetValidatedCurrencyRateAsync` was named as if it only worked
with "currency" rates, but it is called with precious-metal codes (`XAU_TRY`, `XAG_TRY`) as well
as fiat currency codes (`USD_TRY`). After an intermediate rename to `GetRateValidationAsync`,
"rate" remained ambiguous in the context of a service that also exposes display-rate APIs.

**Solution:** Renamed to `GetExchangeRateValidationAsync` — "exchange rate" unambiguously covers
both precious-metal and fiat codes; "Validation" describes the dual-provider cross-validation
pipeline it runs. Contrast with `GetDisplayRatesAsync` (aggregated UI-ready payload, no provider
detail) — callers that need full provider/anomaly diagnostics use `GetExchangeRateValidationAsync`;
callers that need a simple operative price use `GetDisplayRatesAsync`.

Files changed: `IExchangeRateService.cs`, `ExchangeRateService.cs` (implementation + 2 internal
call sites in `GetDisplayRatesAsync`), `GetHealthQuery.cs` (2 call sites for XAU_TRY and USD_TRY).

---

### Refinement 4 — ExchangeRate Covering Index

**Problem:** `ExchangeRateConfiguration.cs` had **two** indexes:

1. `(Provider, CurrencyCode, QueryDate)` — the primary composite index used by all queries
2. `(CurrencyCode, QueryDate)` — a standalone index added speculatively; never used by any query

Also, `GetHistoricalAverageAsync` runs an `AVG(BuyingPrice)` aggregate over the composite index
columns, but `BuyingPrice` was a _key lookup_ column (required a separate RID lookup from the
non-clustered index). This is a common covering-index oversight.

**Solution:** In `ExchangeRateConfiguration.cs`:

```csharp
// Before:
builder.HasIndex(r => new { r.Provider, r.CurrencyCode, r.QueryDate });
builder.HasIndex(r => new { r.CurrencyCode, r.QueryDate }); // ← REMOVED (dead index)

// After:
builder
    .HasIndex(r => new { r.Provider, r.CurrencyCode, r.QueryDate })
    .IncludeProperties(r => r.BuyingPrice);  // ← covering column for AVG aggregate
```

Migration `20260321171940_RefactorPriceCalculation` drops the dead index and recreates the
composite index with `IncludeProperties`. No application code change required — the query
automatically benefits from the narrower index scan.

---

## Verification Checklist

- [ ] `dotnet build` → 0 errors
- [ ] `ng build` → 0 errors, 0 warnings
- [ ] GramBased product (gold): formula calculates correctly; all fields stored in DB
- [ ] GramBased product (silver): formula uses XAG_TRY rate; silver fineness applied; all fields stored
- [ ] FixedCost product: Purity/GrossWeight/NetWeight/Workmanship null in DB;
      `FixedCost` + `FixedCostCurrency` stored; selling price = `FixedCost × (1 + ProfitMargin%)`
- [ ] DB CHECK constraint `CK_Products_PricingMode` exists and rejects invalid combinations
- [ ] GramBased → FixedCost mode switch on update: old purity/weight/workmanship nulled out in DB
- [ ] FixedCost → GramBased mode switch on update: `FixedCost`/`FixedCostCurrency` nulled out
- [ ] Editing an existing FixedCost product's description (no price change) does NOT update `FixedCostCurrency`
- [ ] EUR tenant creates FixedCost product → `FixedCostCurrency = EUR`; tenant switches to TRY →
      correct TRY amount displayed via EUR_TRY rate; `FixedCostCurrency` stays EUR
- [ ] Product list page with mixed GramBased + FixedCost items loads without errors
- [ ] Price sort on product list: mixed GramBased + FixedCost page sorted correctly by TRY-equivalent in SQL (verify via SQL Server Profiler — `ORDER BY CASE WHEN … END OFFSET/FETCH` visible, no in-memory sort)
- [ ] `GetProductsQuery` fiat rate fetching handles a page with both USD and EUR FixedCost products
- [ ] TenantCategorySettings `DefaultPricingMode = FixedCost` → selecting that category in product
      form auto-switches the pricing mode toggle (create mode only, not edit mode)
- [ ] Pricing mode toggle auto-fill does NOT override existing mode in edit mode
- [ ] Product form FixedCost mode: karat/weight/workmanship fields hidden; `fixedCost` input shown
      with currency symbol; `computedCost` does not mutate hidden fields
- [ ] Product form second-open (after close): `pricingMode` resets to `GramBased`
- [ ] `pricingMode` and `metalType` sent as numeric values in form data, not as strings
- [ ] `GET /products/{shortCode}` (public): no `profitMargin`, `fixedCost`, `fixedCostCurrency`
      in JSON response for both GramBased and FixedCost products
- [ ] `GET /products/{id}` (authenticated): `fixedCost`, `fixedCostCurrency`, `pricingMode`, `metalType` all present
- [ ] Product list purity column shows `—` for FixedCost products, not `null` or `"0"`
- [ ] Silver product `metalRateDisplay` shows XAG_TRY rate (not XAU_TRY)
- [ ] Cross-field validator rejects gold karat (e.g. `Karat.K18`) with `MetalType.Silver` combination
- [ ] Cross-field validator rejects silver fineness (e.g. `Karat.Silver925`) with `MetalType.Gold` combination
- [ ] TenantCategorySettings UI: `DefaultPricingMode` toggle saves correctly alongside `ProfitMargin`
- [ ] All new i18n keys present in TR/EN/DE translation files (including `MetalType.Gold`, `MetalType.Silver`)
- [ ] NSwag `PricingMode` and `MetalType` types audited post-regeneration before any frontend code is written

---

## Decisions

| Decision                                    | Value                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| ------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Purity/weight/workmanship in FixedCost mode | Nullable at DB level; cleared by handler on mode switch; enforced by DB CHECK constraint                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| `FixedCost` field name                      | Kept as-is in code; UI label is **"Maliyet Fiyatı"** to clarify it is the cost basis, not the selling price                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| `FixedCostCurrency` currency selection      | **User-selectable** on both create and update (TRY / USD / EUR). The form defaults to the tenant's preferred currency but the user can override it freely. There is no snapshot-only restriction. The tenant-currency fallback in the handler is a safety net for direct API calls that bypass the validator.                                                                                                                                                                                                                                                                                              |
| Price sort strategy                         | **DB-level `ORDER BY CASE WHEN` with live rate parameters.** `goldRate` + `silverRate` (from `GetDisplayRatesAsync` 3-tuple) + `GetFiatTryRatesAsync([USD, EUR])` provide TRY conversion factors captured as local `decimal` variables. EF Core translates them as SQL `@parameters` inside a `CASE WHEN` expression — all modes/metal types produce a TRY-equivalent sort key. Full `OFFSET/FETCH` pagination stays in SQL Server. No schema migration, no in-memory loading. `else` branch = TRY (rate 1). Adding a new currency requires one new ternary step + one new rate in `GetFiatTryRatesAsync`. |
| Multi-currency FixedCost lists              | `GetFiatTryRatesAsync(IEnumerable)` fetches all needed rates in one call — used for **both** price sort (TRY sort key) and display enrichment (converting FixedCost to display currency).                                                                                                                                                                                                                                                                                                                                                                                                                  |
| TenantCategorySettings extras               | `DefaultPricingMode` only — no default price amount                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| `DefaultPricingMode` enforcement            | Pre-fill hint only — not enforced server-side. OpenAPI description should document this.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| Silver support                              | `MetalType.Silver` uses XAG_TRY from `GetDisplayRatesAsync` 3-tuple; silver fineness constants in `KaratFineness` (`Silver800/835/925/999`); validator enforces MetalType/Karat cross-field consistency                                                                                                                                                                                                                                                                                                                                                                                                    |
| Backward compatibility                      | None needed — existing products default to `GramBased` + `Gold` via migration column defaults                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                              |
| `FixedCostInfo` as computed property        | Implemented as a computed getter/setter on `Product` backed by existing `FixedCost` + `FixedCostCurrency` columns. No EF owned-entity navigation, no schema migration. `builder.Ignore(p => p.FixedCostInfo)` in `ProductConfiguration` prevents EF from mapping the computed property itself.                                                                                                                                                                                                                                                                                                             |
| `ProfitMargin` requirement                  | Required for both modes; selling price always applies markup                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| Public endpoint confidential data           | Structural absence from `GetProductByShortCode`; pricing mode displayed publicly (acceptable — does not reveal cost data)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| Public endpoint FixedCost display price     | Use `profitMargin: 0` internally for public price calculation — cost basis only shown, no markup leaked                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |

---

## Notes

- `GetProductByShortCode` public endpoint never populates `ProfitMargin`, `FixedCost`, or
  `FixedCostCurrency` regardless of who the caller is. This is a design decision, not a runtime
  filter — avoids exposing cost/margin data publicly.
- The `isOwner` flag on `ProductDto` is retained for UI purposes (edit button visibility) but
  must not be used to gate confidential pricing fields.
- `FixedCostCurrency` is **user-selectable** on both create and update (TRY / USD / EUR). The
  form defaults to the tenant's preferred currency but the user can change it. The backend validator
  requires `FixedCostCurrency` for FixedCost mode; the handler also falls back to `product.FixedCostCurrency`
  and then `tenant.PreferredCurrency` as a safety net.
- Price sort is **DB-level `ORDER BY CASE WHEN`**: live `goldRate` (already fetched for display)
  and `GetFiatTryRatesAsync([USD, EUR])` rates are captured as local `decimal` variables before
  the EF query. EF Core translates them as SQL `@parameters` in a `CASE WHEN` expression —
  GramBased/Gold products sort by `(Workmanship + KaratFineness) × NetWeight × goldRate × markup`
  converted to TRY; GramBased/Silver products use `silverRate` instead; FixedCost products sort
  by `FixedCost × fxRate × markup` also in TRY. All modes/metal types share the same monetary
  unit in `ORDER BY`, so `OFFSET/FETCH` pagination stays in SQL Server. No in-memory loading,
  no schema migration. `GetFiatTryRatesAsync` is reused for the enrichment loop's display
  price calculation — a single fetch serves both purposes.
- The DB CHECK constraint `CK_Products_PricingMode` is the last line of defence. It will reject
  any write that violates the field invariant (e.g., a GramBased product with a non-null
  `FixedCost`), even if the handler logic has a bug.
