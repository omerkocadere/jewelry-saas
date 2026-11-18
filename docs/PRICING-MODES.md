# Pricing Mode Reference — GramBased & FixedCost

> Authoritative reference for how product pricing works across all layers.
> For exchange rate internals, see `Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md`.

---

## Overview

Every product has a **PricingMode** that determines how its selling price is calculated:

| Mode          | Formula                                                                  | When to Use                                      |
| ------------- | ------------------------------------------------------------------------ | ------------------------------------------------ |
| **GramBased** | `(Workmanship + Fineness) * NetWeight * MetalRate * (1 + ProfitMargin%)` | Weight-priced jewelry (gold, silver)             |
| **FixedCost** | `FixedCost * ConversionRate * (1 + ProfitMargin%)`                       | Non-weight items, composite jewelry, accessories |

Both modes share `ProfitMargin` as the markup percentage. The key difference is what forms the **cost basis**: live metal rates vs. a user-entered fixed amount.

**Price is cost plus the margin.** `ProductCost` owns that arithmetic and
`ProductEnrichment.CalculatePrice` is `cost × (1 + margin/100)` over it.

### Cost and target in fine gold

`ProductCost.PureGoldOf`/`PureSilverOf` answer a gram-based piece's cost in its own fine metal with
**no rate in the expression**: `(İşçilik + Milyem) × NetGram`, has altın for gold and has gümüş for
silver alike — a 925 bracelet of 40 g with 120 milyem of labour carries `(0.120 + 0.925) × 40 = 41.800`
g of fine silver, whatever gold or silver costs today. **A fixed-cost piece has no has value at all** —
it earns money in its own currency (`FixedCostProfit`, see POS-SALES-SYSTEM.md § What a fiş earned),
never grams of anything. `ProductCost.MoneyOf` is the one that needs a rate — the metal gram rate for a
gram-based piece, or the cross-rate into the display currency for a fixed-cost one — and comes back
`null` while the feed is down, never zero, which would report a piece that cost nothing.

> **Confidential, and the set is one list in `ProductConfidentiality`** — cost, target, `Workmanship`,
> `ProfitMargin`, `FixedCost`, `FixedCostCurrency` — applied by every read path on the way out, gated on
> `ICurrentUser.CanSeeProductCost` — wider than the admins, because a stock officer types these in.
> Which question to ask, and the traps under it, are in auth/ROLES-AND-VISIBILITY.md.
>
> **A field is confidential if the cost can be rebuilt from it**, not only if it is named cost.
> `(Workmanship + Fineness) × NetWeight` *is* the cost, and the product screen prints that subtraction
> under it; cost in has times the visible gram rate is the cost in lira. Nulling one of them and
> leaving the others redacts nothing, which is what the three read paths each did differently until
> they were given one gate.
>
> **Ownership is not the test.** A seller belongs to the tenant and still may not see it. Ownership
> answers a different question on the scan path — what a *stranger* sees of the barcode, the sale block
> and the name of whoever rang it up — and `ScanProductQuery.NullConfidentialFields` keeps only that.
>
> What a seller uses instead of the cost is the tenant's latitude; see POS-SALES-SYSTEM.md.

**Aggregated, this is "Has Altın" — one figure, on every screen that prints those two words.**
`StockValuation` (`Application/Products/Common/`) sums the same `(İşçilik + Milyem) × NetGram` over
active stock, mirrored into SQL and pinned against `ProductCost` piece for piece, and both readers
compose on it: `GetTenantReportQuery` for the dashboard and `GetAssetsQuery` for the Mağaza Mevcudu
screen's shelf half. A drawer's valuables carry no işçilik, so they need no second *rule* — but they do
need the tenant's own figures, and Mağaza Mevcudu reads them off the request's `ValuationBoard`
(`VaultHoldings.Of` → `FineValuation.Of`), the same board the Kasa card, a transfer and a fiş read: a
çeyrek, gold of any karat and a silver bar each at the tenant's own çarpan for it, the hallmark or the catalog standing in
where it has set none; unbarcoded jewellery always at its hallmark, with no row of the tenant's and no
fiş to count it. Both halves therefore
answer "what would a fiş count this at", which is what lets them be added under one heading.

**Because it spends işçilik it is a cost, and every screen showing it is gated.** The dashboard is
TenantAdmin/SuperAdmin at the endpoint; Mağaza Mevcudu routes its answer through
`ProductConfidentiality.Redact(AssetsDto, …)`, which withholds the shelf's has, each hallmark row's has,
what fixed-cost stock cost, and the headline containing them — the headline too, because the drawer half
stays visible and one subtraction would give the hidden half straight back. Withheld is `null`, never
nought.

**Still never printed: both figures for the same pieces.** A piece's has and the physical metal inside it
differ by the tenant's own labour (5,131 against 4,626 on the fixture ring), so a screen showing the pair
invites a subtraction that reads as a permanent loss. No screen does.

**Sold pieces are counted at the same has, read rather than recomputed.** Every sale seals the figure
when the piece goes out, on the fiş line (`SaleDocumentItem.FineValue`), and the sales report reads
the lines of completed fişler and nothing else — so an edit to a card cannot restate a closed sale, and a
cancelled fiş stops counting. `Product.SoldFineValue` is the same figure kept on the card, for the product
screen and the stock report; the sales report never reads it. A sale neither seal could value is reported as
unvalued (`SalesReportDto.UnvaluedSaleCount`) rather than summed as nought; see POS-SALES-SYSTEM.md
§ What a fiş earned.

The sealed figure is a cost like every other has that spends işçilik, so `ProductConfidentiality`
withholds `ProductBaseDto.SoldFineValue` wherever it withholds `FineCost` — the product card prints it
only for a reader who may see a cost.

---

## Domain Model

### Core Enums

**`PricingMode`** (`Domain/Products/PricingMode.cs`)

| Value       | Int | Description                                                                  |
| ----------- | --- | ---------------------------------------------------------------------------- |
| `GramBased` | 0   | Price from metal weight x purity x live spot rate. Default for all products. |
| `FixedCost` | 1   | Price from a fixed cost basis. No weight/purity fields.                      |

**`MetalType`** (`Domain/Products/MetalType.cs`)

| Value    | Int | Spot Rate Pair                                |
| -------- | --- | ---------------------------------------------- |
| `Gold`   | 0   | `HAS_ALTIN` (TRY), `HAS_USD`, `HAS_EUR`        |
| `Silver` | 1   | `GUMUS_TL` (TRY), `XAG_USD`, `XAG_EUR`         |

Only relevant for GramBased products. Determines which metal gram rate is fetched from the exchange rate service.

**`DisplayCurrency`** (`Domain/Common/DisplayCurrency.cs`)

| Value | Int | Notes         |
| ----- | --- | ------------- |
| `TRY` | 1   | Turkish Lira  |
| `USD` | 2   | US Dollar     |
| `EUR` | 3   | Euro          |

There is no `None` member — the enum starts at `1`. Absence is expressed by the column being null (`DisplayCurrency?`), not by a sentinel.

**`Karat`** (`Domain/Products/Karat.cs`)

Purity values for both gold and silver:

| Gold Karats                                                                                  | Silver Ayar                                                                |
| -------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------- |
| `Karat8` (8), `Karat10` (10), `Karat14` (14), `Karat18` (18), `Karat22` (22), `Karat24` (24) | `Silver800` (800), `Silver835` (835), `Silver925` (925), `Silver999` (999) |

Like `DisplayCurrency`, `Karat` declares no `None` member. A product without a purity carries `null` (`Karat?`).

Each value has a corresponding fineness constant in `KaratFineness` (e.g. `Karat14Fineness = 0.585m`). These constants are EF LINQ-safe and can be referenced directly in expression trees. Runtime helpers (`GetFineness()`, `GetDisplayString()`, `ToLabelString()`, `IsValidFor()`) live in `KaratExtensions` as extension methods on `Karat` and must only be called after data is materialized.

Cross-field validation enforces that gold karats are only used with `MetalType.Gold` and silver ayar values only with `MetalType.Silver`, via the `Karat.IsValidFor(MetalType)` extension method.

### Product Entity

`Product` (`Domain/Products/Product.cs`) — fields arranged by pricing mode:

**Shared fields (both modes):**

| Property       | Type           | Notes                                                             |
| -------------- | -------------- | ----------------------------------------------------------------- |
| `PricingMode`  | `PricingMode`  | Defaults to `GramBased`                                           |
| `ProfitMargin` | `decimal`      | Percentage markup (e.g. 15.00 = 15%). Required for both modes.    |
| `Code`         | `string`       | Product SKU, unique within tenant                                 |
| `State`        | `ProductState` | Draft → Active → Sold / Archived (also `Deleted` via soft-delete) |
| `IsPublic`     | `bool`         | Whether accessible via public short-code URL                      |
| `ShortCode`    | `string`       | Sqids-encoded (TenantId, ProductId) for QR codes                  |

**GramBased-only fields:**

| Property      | Type        | Notes                                                                                |
| ------------- | ----------- | ------------------------------------------------------------------------------------ |
| `MetalType`   | `MetalType?` | Gold or Silver. Null for FixedCost products.                                        |
| `Purity`      | `Karat?`    | Metal purity. Null for FixedCost products.                                          |
| `GrossWeight` | `decimal?`  | Scale weight (tarti agirligi). Informational — printed on labels.                    |
| `NetWeight`   | `decimal?`  | Calculation weight. Defaults to GrossWeight; can differ for stone-subtracted pieces. |
| `Workmanship` | `decimal?`  | **Milyem** coefficient added to fineness — 100 milyem of labour is `0.100`. Range: **[0, 0.999]**, `decimal(8,3)`. |

**FixedCost-only fields:**

| Property            | Type              | Notes                                                                                              |
| ------------------- | ----------------- | -------------------------------------------------------------------------------------------------- |
| `FixedCost`         | `decimal?`        | Cost basis (maliyet fiyati). User-entered amount.                                                  |
| `FixedCostCurrency` | `DisplayCurrency?` | Currency of the fixed cost. Null for GramBased.                                                   |
| `FixedCostInfo`     | `FixedCostInfo?`  | Computed property — combines `FixedCost` + `FixedCostCurrency` into a value object. Not persisted. |

**Mode invariant:** When one mode's fields are populated, the other mode's fields are null:

- GramBased: `MetalType/Purity/GrossWeight/NetWeight/Workmanship` are set, `FixedCost = null`, `FixedCostCurrency = null`
- FixedCost: `FixedCost` and `FixedCostCurrency` are set, `MetalType/Purity/GrossWeight/NetWeight/Workmanship = null`

### FixedCostInfo Value Object

`FixedCostInfo` (`Domain/Products/FixedCostInfo.cs`) is a `sealed record` that enforces cost + currency always travel together:

```csharp
public sealed record FixedCostInfo(decimal Cost, DisplayCurrency Currency);
```

Exposed via the computed `Product.FixedCostInfo` property. EF Core ignores it — the underlying columns (`FixedCost`, `FixedCostCurrency`) are the backing store.

### TenantCategorySetting

Each tenant can configure per-category defaults. Scoped by `(TenantId, CategoryId)` with a unique composite index:

| Property             | Type          | Notes                                                                                  |
| -------------------- | ------------- | -------------------------------------------------------------------------------------- |
| `TenantId`           | `int`         | FK to `Tenants`. Part of the unique constraint.                                        |
| `CategoryId`         | `int`         | FK to `Categories`. Part of the unique constraint.                                     |
| `DefaultPricingMode` | `PricingMode` | Pre-fills the form when creating a product in this category. Hint only — not enforced. |
| `ProfitMargin`       | `decimal`     | Default profit margin for the category.                                                |

### Domain Errors

Product pricing errors are defined as `static readonly` in `ProductErrors.cs`. Currently no pricing-specific errors exist — validation is handled entirely by FluentValidation in the Application layer. General product errors (not-found, code-conflict, image-deletion, etc.) live in the same file.

---

## Database Schema (EF Core)

`ProductConfiguration.cs` defines the column types and constraints:

| Column              | SQL Type        | Nullable | Default         | Notes                                                                           |
| ------------------- | --------------- | -------- | --------------- | ------------------------------------------------------------------------------- |
| `PricingMode`       | `int`           | No       | `0` (GramBased) | Enum -> int conversion                                                          |
| `MetalType`         | `int`           | Yes      | —               | Enum -> int. Nullable (`MetalType?`); null on FixedCost.                        |
| `Purity`            | `int`           | Yes      | —               | Karat enum -> int. Nullable (`Karat?`); null on FixedCost.                      |
| `GrossWeight`       | `decimal(9,2)`  | Yes      | —               | Up to 9,999,999.99 g. Two decimals — a jeweler's scale reads 2, never 3.        |
| `NetWeight`         | `decimal(9,2)`  | Yes      | —               | Up to 9,999,999.99 g. Same precision as `GrossWeight`.                          |
| `Workmanship`       | `decimal(8,3)`  | Yes      | —               | 5 integer + 3 decimal digits. Intentionally wider than domain rule — see below. |
| `FixedCost`         | `decimal(18,2)` | Yes      | —               | Standard monetary precision                                                     |
| `FixedCostCurrency` | `int`           | Yes      | —               | Enum -> int. Nullable; null on GramBased.                                       |
| `ProfitMargin`      | `decimal(6,2)`  | No       | —               | Up to 9,999.99%                                                                 |

**`FixedCostInfo`** is ignored by EF Core (`builder.Ignore(p => p.FixedCostInfo)`).

### Workmanship Precision Note

`Workmanship` is `decimal(8,3)` which allows values up to 99,999.999 — far wider than the domain rule of [0, 100). This is intentional: EF Core 10 infers the SQL parameter type for `goldParam`/`silverParam` in the price-sort expression tree from the adjacent `Workmanship` column precision. The wider precision prevents arithmetic overflow for gold rates up to ~99,999 TRY/gram. Do not tighten this column without reviewing `GetProductsQuery` price sorting.

### Indexes

| Index     | Columns                | Type       | Purpose                              |
| --------- | ---------------------- | ---------- | ------------------------------------ |
| Unique    | `TenantId, Code`       | Unique     | Prevent duplicate SKUs within tenant |
| Single    | `Code`                 | Non-unique | SuperAdmin cross-tenant search       |
| Single    | `ShortCode`            | Non-unique | Public URL lookup                    |
| Composite | `TenantId, StoreId`    | Non-unique | Products-by-store queries            |
| Composite | `TenantId, CategoryId` | Non-unique | Products-by-category queries         |
| Single    | `TrashedAt`            | Non-unique | Deleted products (30-day retention)  |

`TenantId` standalone index is auto-added by `ApplicationDbContext.ConfigureEntityIndexes()`.

---

## Price Calculation

### In-Memory Enrichment

`ProductEnrichment.CalculatePrice()` (`Application/Products/Common/ProductEnrichment.cs`) handles all price computation. It receives a `PriceCalculationContext` containing pre-fetched rates and returns `(decimal Price, DisplayCurrency Currency)`.

**GramBased formula:**

```
Price = RoundMoney((Workmanship + Fineness) * NetWeight * MetalRate * (1 + ProfitMargin / 100))
```

Where:

- **Fineness** = `Purity.GetFineness()` (`KaratExtensions`) — dictionary lookup; called after materialization, not inside EF LINQ
- **MetalRate** = gold or silver gram rate already in the tenant's display currency (direct rate, no intermediate conversion)

**FixedCost formula:**

```
Price = RoundMoney(FixedCost * ConversionRate * (1 + ProfitMargin / 100))
```

Where:

- **ConversionRate** = multiplier from `FixedCostCurrency` to the tenant's display currency (e.g. USD -> TRY). Self-conversion = 1.0. Must be `> 0m` — a zero or null rate produces `(0, displayCurrency)`.

All prices are rounded with `ValuationMath.RoundMoney` — two decimals, half away from zero, the one rule every money figure in the module uses. Returns `(0, displayCurrency)` when required rates are unavailable.

### PriceCalculationContext

Built once per query, reused across all items in the enrichment loop:

```csharp
public sealed record PriceCalculationContext(
    MetalRatesResult Metals,
    DisplayCurrency DisplayCurrency,
    IReadOnlyDictionary<DisplayCurrency, decimal?> ConversionRates
)
{
    public MetalRate? Gold => Metals.Gold;
    public MetalRate? Silver => Metals.Silver;
}
```

- `Gold` / `Silver` — convenience accessors to gram rates already in the display currency, with provider info
- `ConversionRates` — `sourcePrice * factor = displayPrice` for each supported currency

### SQL-Level Price Sorting

When `OrderBy = "price"`, `GetProductsQuery` builds an EF LINQ expression tree that EF Core translates to a SQL `CASE WHEN` expression. This keeps pagination correct (`OFFSET/FETCH` in SQL).

The expression uses:

- **Flat ternary chains** over `Karat` enum values (not `GetFineness()` — extension methods cannot be translated to SQL; `KaratFineness` const fields are used instead)
- **Captured local `decimal` variables** as SQL parameters for `goldParam`, `silverParam`, `tryParam`, `usdParam`, `eurParam`
- **Both pricing modes** in a single expression: GramBased branch computes the full formula, FixedCost branch multiplies by the appropriate conversion rate

```
ORDER BY CASE
  WHEN PricingMode = 0 THEN  -- GramBased
    (Workmanship + CASE Purity WHEN 14 THEN 0.585 ... END)
    * NetWeight * (CASE MetalType WHEN 0 THEN @goldParam ELSE @silverParam END)
    * (1 + ProfitMargin / 100)
  ELSE  -- FixedCost
    FixedCost * (CASE FixedCostCurrency WHEN 2 THEN @usdParam WHEN 3 THEN @eurParam ELSE @tryParam END)
    * (1 + ProfitMargin / 100)
END
```

**Price sort failure behavior:**

- If the **gold** rate is unavailable, the entire query **fails** with `ExchangeRateErrors.GoldRateUnavailable` — no products are returned.
- If the **silver** rate is unavailable, it degrades to `0m` (silver products sort to bottom). The query succeeds.
- This asymmetry exists because gold is the primary metal. Non-price sorts are unaffected.

Non-price sorts are the columns the list declares (`GetProductsQuery.SortableBy`) and are unaffected by pricing mode.

---

## Exchange Rate Integration

Product pricing relies on two service methods from `IExchangeRateService`:

| Method                                     | Returns                                          | Used For                            |
| ------------------------------------------ | ------------------------------------------------ | ----------------------------------- |
| `GetMetalRatesAsync(DisplayCurrency)`      | `MetalRatesResult` (gold/silver gram rates)      | GramBased price calculation         |
| `GetConversionRatesAsync(DisplayCurrency)` | `IReadOnlyDictionary<DisplayCurrency, decimal?>` | FixedCost cross-currency conversion |

Both use **direct cross-rates** (e.g. `HAS_USD` for gold in USD, `EUR_USD` for euros in dollars). There is no intermediate TRY conversion.

Rates are fetched **once per query** and reused across all products in the response.

---

## Application Layer

### DTOs

Three-level DTO hierarchy:

| DTO                 | Extends          | Used By                                                    | ProfitMargin                                                      |
| ------------------- | ---------------- | ---------------------------------------------------------- | ----------------------------------------------------------------- |
| `ProductBaseDto`    | —                | Abstract base                                              | Not present                                                       |
| `ProductSummaryDto` | `ProductBaseDto` | `GET /api/products` (paginated list)                       | `decimal` (non-nullable, always visible — authenticated endpoint) |
| `ProductDto`        | `ProductBaseDto` | `GET /api/products/{id}`, `GET /api/products/short/{code}` | `decimal?` (nullable — nulled for non-owner on public endpoint)   |

**`ProductBaseDto`** contains all pricing fields:

- Shared: `PricingMode`, `MetalType`, `Purity`, `Price`, `CurrencyCode`
- GramBased: `GrossWeight`, `NetWeight`, `Workmanship`
- FixedCost: `FixedCost`, `FixedCostCurrency`
- Internal: `FixedCostInfo` (computed, `[JsonIgnore]`), `CategoryCode` (i18n key, `[JsonIgnore]`)

**`ProductDto`** adds detail-only fields: `MetalRateDisplay`, `MetalRateProvider`, `Images`, `Description`, `IsOwner`, `AccessWarnings`. Also has `[JsonIgnore]` fields for authorization: `TenantId`, `TenantPreferredCurrency`, `TenantAllowPublicProducts`.

**`ProductSummaryDto`** adds list-only fields: `MainImageKey` (`[JsonIgnore]`, used to generate S3 URLs), `MainImage` (thumbnail URLs).

### Commands and Validation

**`CreateProductCommand`** / **`UpdateProductCommand`** — both use `[FromForm]` binding (multipart for image uploads). Validation is conditional on `PricingMode`:

| Mode      | Required Fields                                      | Opposing-Mode Fields                                                 |
| --------- | ---------------------------------------------------- | -------------------------------------------------------------------- |
| GramBased | `Purity`, `GrossWeight`, `NetWeight`, `Workmanship`  | `FixedCost`, `FixedCostCurrency` — not validated, cleared by handler |
| FixedCost | `FixedCost` (> 0.01), `FixedCostCurrency` (not null) | `Purity`, weights, `Workmanship` — not validated, cleared by handler |

Additional cross-field rules:

- `NetWeight <= GrossWeight`
- `Purity.IsValidFor(MetalType)` — gold karats only with Gold, silver ayar only with Silver
- `ProfitMargin in [0, 10000)` — shared across both modes

Both the create and update commands enforce the mode invariant through **one shared helper** —
`ProductHandlerHelpers.ApplyPricingMode(product, request)` — rather than each repeating the logic:

```csharp
internal static void ApplyPricingMode(Product product, IProductFormCommand request)
{
    product.PricingMode = request.PricingMode;
    product.ProfitMargin = request.ProfitMargin;

    if (request.PricingMode == PricingMode.FixedCost)
    {
        product.FixedCostInfo = new FixedCostInfo(request.FixedCost!.Value, request.FixedCostCurrency!.Value);
        // GramBased fields are meaningless for fixed-cost products — always null them out.
        product.MetalType = null;
        product.Purity = null;
        product.GrossWeight = null;
        product.NetWeight = null;
        product.Workmanship = null;
    }
    else // GramBased
    {
        product.MetalType = request.MetalType;
        product.Purity = request.Purity;
        product.GrossWeight = request.GrossWeight!.Value;
        product.NetWeight = request.NetWeight!.Value;
        product.Workmanship = request.Workmanship!.Value;
        // FixedCost fields are meaningless for gram-based products — always null them out.
        product.FixedCostInfo = null;
    }
}
```

Create calls it after `Adapt<Product>()` so Mapster's implicit copies are overridden with
guaranteed-correct values; update calls it on the loaded entity. Either way the invariant holds
even if the client sends extraneous fields.

### Query Handlers

**`GetProductsQuery`** — authenticated list endpoint:

1. Fetches tenant's `PreferredCurrency` from DB. **SuperAdmin** (no TenantId) defaults to `DisplayCurrency.TRY`.
2. Fetches metal rates + conversion rates in one call each
3. Pre-filters with `.ExcludeTrashed()` (excludes soft-deleted products)
4. Applies filters: `CategoryId`, `State`, `IsPublic`, `StoreId`, `TenantId`, `PricingMode`, `MetalType`, `SearchTerm` (on `Code`)
5. **`MetalType` filter implicitly narrows to GramBased**: the predicate is `p.PricingMode == GramBased && p.MetalType == value`. Sending `MetalType` without `PricingMode=GramBased` will exclude all FixedCost products.
6. If `OrderBy = "price"`: builds SQL expression tree with live rate parameters. **Fails** if gold rate is unavailable.
7. Projects to `ProductSummaryDto`, enriches price + category name + thumbnail URLs in memory

**`ScanProductQuery`**, its ShortCode path — public/owner access via QR code:

1. Decodes ShortCode → (TenantId, ProductId) via `IShortCodeService`
2. Reads the piece in that tenant's scope (`InTenantAsync`), whoever scans it — soft-delete filter stays active
3. **State validation** (applies to ALL callers including SuperAdmin/Owner): only `Draft`, `Active`, and `Sold` products are accessible. `Archived` and `Deleted` products return not-found.
4. **Authorization**: SuperAdmin always, Owner always, Public only if `Active|Sold + IsPublic + TenantAllowPublicProducts`
5. Enriches price, metal rate display, category name, image gallery
6. **Field masking for non-owners** (after price calculation): nulls `ProfitMargin`, `Workmanship`, `FixedCost`, `FixedCostCurrency`, and `MetalRateProvider`

> **Critical ordering:** Field masking MUST happen after `CalculatePrice()` — the calculation reads `FixedCostInfo` which is derived from `FixedCost` + `FixedCostCurrency`. Masking before calculation would silently produce zero prices for FixedCost products.

---

## API Endpoints

`Api/Endpoints/Products.cs`:

| HTTP   | Route                              | Auth                          | Returns                            | Notes                        |
| ------ | ---------------------------------- | ----------------------------- | ---------------------------------- | ---------------------------- |
| GET    | `/api/products/scan/{code}`        | Anonymous                     | `ProductDto`                       | Public + owner access        |
| GET    | `/api/products`                    | Authenticated                 | `PaginatedList<ProductSummaryDto>` | List with filters            |
| GET    | `/api/products/{id}`               | Authenticated                 | `ProductDto`                       | Detail for editing           |
| POST   | `/api/products`                    | TenantAdmin                   | `int` (created ID)                 | `[FromForm]` multipart       |
| PUT    | `/api/products/{id}`               | TenantAdmin                   | 204                                | `[FromForm]` multipart       |
| DELETE | `/api/products/{id}`               | TenantAdmin                   | 204                                | Soft-delete (moves to trash) |
| GET    | `/api/products/trash`              | Authenticated                 | `PaginatedList<DeletedProductDto>` | Trashed products             |
| POST   | `/api/products/trash/{id}/restore` | TenantAdmin **or** SuperAdmin | 204                                | Restore from trash           |
| DELETE | `/api/products/trash/{id}`         | TenantAdmin **or** SuperAdmin | 204                                | Permanent delete             |
| POST   | `/api/products/trash/bulk-delete`  | TenantAdmin **or** SuperAdmin | `BulkDeleteResultDto`              | Bulk permanent delete        |
| POST   | `/api/products/trash/empty`        | TenantAdmin **or** SuperAdmin | `BulkDeleteResultDto`              | Empty trash                  |
| GET    | `/api/products/categories`         | Authenticated                 | `List<CategoryDto>`                | Dropdown data                |
| POST   | `/api/products/labels`             | TenantAdmin                   | PDF bytes                          | Label generation             |
| PATCH  | `/api/products/{id}/available`     | TenantAdmin                   | 204                                | Mark as available            |

There is no mark-as-sold endpoint: a piece is sold only by a fiş (`POST /api/Sales`, see POS-SALES-SYSTEM.md § What a seller may agree to). Most mutation endpoints require `TenantAdmin`. Trash management endpoints (restore, permanent delete, bulk delete, empty) accept `TenantAdmin **or** SuperAdmin`.

### Form Binding and Culture

Create and Update endpoints use `[FromForm]` for multipart image uploads. Decimal fields (`GrossWeight`, `NetWeight`, `Workmanship`, `ProfitMargin`, `FixedCost`) are sent as JavaScript `Number.toString()` (dot decimal separator).

ASP.NET Core Minimal API `[FromForm]` binding uses `CultureInfo.InvariantCulture` (hardcoded in `RequestDelegateFactory`), **not** the request's culture. This means decimal parsing is culture-invariant regardless of the `Accept-Language` header.

---

## Frontend

### Product Form Dialog

`product-form-dialog.ts` — a Signal Forms form with conditional sections per pricing mode:

- **PricingMode toggle**: switches visible form sections. GramBased shows purity/weight/workmanship fields; FixedCost shows cost + currency selector.
- **Auto-fill behaviors**:
  - Category selection -> pre-fills `DefaultPricingMode` and `ProfitMargin` from `TenantCategorySetting`
  - `GrossWeight` change -> auto-fills `NetWeight` if NetWeight was not manually overridden
  - Category code prefix -> auto-generates product code
- **Formula visualization**: the template shows the applicable pricing formula based on the selected mode
- **FixedCostCurrency**: defaults to the tenant's preferred currency but can be changed freely

### Product List

`product-list.ts` — paginated DataTable with filters including:

- **PricingMode filter**: dropdown to filter by GramBased or FixedCost
- **MetalType filter**: conditionally visible — only shown when GramBased is selected (or no filter)
- **Price column**: displays the enriched calculated price with currency symbol

### Karat Options

`product-helpers.ts` exports `KARAT_OPTIONS` — a complete list of purity values with fineness decimals, numeric values, and display labels. Used for dropdown population in forms and filter panels.

---

## Confidential Field Access Control

Certain fields reveal the store's cost structure and are masked depending on the caller:

| Field               | Authenticated Owner | Public / Non-Owner                            |
| ------------------- | ------------------- | --------------------------------------------- |
| `ProfitMargin`      | Visible             | `null`                                        |
| `Workmanship`       | Visible             | `null`                                        |
| `FixedCost`         | Visible             | `null`                                        |
| `FixedCostCurrency` | Visible             | `null`                                        |
| `MetalRateProvider` | Visible             | `null`                                        |
| `Price`             | Visible             | **Visible** (calculated, final selling price) |
| `GrossWeight`       | Visible             | **Visible**                                   |
| `NetWeight`         | Visible             | **Visible**                                   |
| `Purity`            | Visible             | **Visible**                                   |
| `MetalRateDisplay`  | Visible             | **Visible**                                   |

The public endpoint returns the final selling price and weight/purity info but never the markup inputs used to derive it.

> **Information disclosure note:** For GramBased products, the public response includes `Price`, `Purity`, `NetWeight`, `GrossWeight`, and `MetalRateDisplay`. Combined with the known pricing formula, an observer could approximately reverse-engineer `Workmanship + ProfitMargin`. This is an accepted trade-off — most jewelry industry pricing is semi-transparent.

---

## Mode Transition Rules

Products can transition between pricing modes via the Update endpoint:

- **GramBased -> FixedCost**: GramBased fields (`Purity`, weights, `Workmanship`) are cleared; FixedCost fields are set.
- **FixedCost -> GramBased**: FixedCost fields (`FixedCost`, `FixedCostCurrency`) are cleared; GramBased fields are set.

The handler explicitly clears opposing-mode fields on every update — the client does not need to send null values for fields it's "removing".

---

## Key Architectural Decisions

1. **Nullable enums over sentinel values**: `Purity`, `MetalType` and `FixedCostCurrency` are nullable enum columns (`Karat?`, `MetalType?`, `DisplayCurrency?`); neither `Karat` nor `DisplayCurrency` declares a `None` member. A mode's unused fields are simply null, so "not applicable" is one concept in the schema rather than two (null for decimals, a magic zero for enums). The trade-off is explicit null handling in C#, which the nullable reference types already force anyway.

2. **Direct cross-rates (no TRY intermediary)**: Metal rates are fetched directly in the display currency (e.g. `HAS_USD`). No `HAS_ALTIN / USD_TRY` conversion chain — eliminates compounding rounding errors.

3. **SQL-level price sorting**: The pricing formula is duplicated as an EF expression tree rather than sorting in memory. This keeps `OFFSET/FETCH` pagination correct and avoids loading all products into memory.

4. **FixedCostInfo value object**: Ensures cost and currency are always set/cleared atomically. The computed property pattern avoids a separate EF-owned type while maintaining invariant safety.

5. **Workmanship precision headroom**: `decimal(8,3)` is wider than needed for the [0, 100) domain rule. This prevents SQL arithmetic overflow when EF Core infers parameter types from the column for the price-sort expression.

6. **Per-query rate fetching**: Rates are fetched once per request and reused across all products. No per-product rate lookups.

---

---

_Last verified against codebase: September 2026_
