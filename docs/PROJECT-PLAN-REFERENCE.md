# KuyumSmart — Project Reference

**Last Updated**: October 1, 2026

The map: what exists, where it lives, and the decisions you can't read off the code. Depth lives in the
specialist docs — this file points, it does not restate them.

| Subsystem             | Doc                                                                                                 |
| --------------------- | --------------------------------------------------------------------------------------------------- |
| AI Studio             | [AI-STUDIO-SYSTEM.md](ai-studio/AI-STUDIO-SYSTEM.md) · [AI-JEWELRY-IMAGE-PLAYBOOK.md](ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md) |
| API client            | [API-CLIENT.md](platform/API-CLIENT.md)                                                                      |
| Auth & sessions       | [ROLES-AND-VISIBILITY.md](auth/ROLES-AND-VISIBILITY.md) · [COOKIE-AUTH-MIGRATION.md](auth/COOKIE-AUTH-MIGRATION.md) · [CONCURRENT-SESSION-LIMIT.md](auth/CONCURRENT-SESSION-LIMIT.md) · [CROSS-TAB-AUTH-SYNC.md](auth/CROSS-TAB-AUTH-SYNC.md) · [IMPERSONATION.md](auth/IMPERSONATION.md) |
| Caching               | [CACHE-SYSTEM.md](platform/CACHE-SYSTEM.md)                                                                  |
| Compliance (MASAK)    | [MASAK-KVKK.md](compliance/MASAK-KVKK.md) (obligations, the freeze-list screening, and identification at the threshold)                      |
| Dashboard             | [DASHBOARD-THRESHOLDS.md](DASHBOARD-THRESHOLDS.md)                                                  |
| Data access           | [EF-GLOBAL-QUERY-FILTER-WARNING.md](platform/EF-GLOBAL-QUERY-FILTER-WARNING.md)                              |
| Frontend              | [DESIGN-SYSTEM.md](platform/DESIGN-SYSTEM.md) · [I18N-GUIDE.md](platform/I18N-GUIDE.md) · [PWA-SETUP.md](platform/PWA-SETUP.md) |
| Inventory & transfers | [INVENTORY-SCAN.md](rfid/INVENTORY-SCAN.md) · [TRANSFER-REQUESTS.md](TRANSFER-REQUESTS.md)               |
| Marketplace (ikas)    | [IKAS-INTEGRATION.md](marketplace/IKAS-INTEGRATION.md) (orders, and the invoice engine) · [PAYFLEX-EINVOICE-NOTES.md](marketplace/PAYFLEX-EINVOICE-NOTES.md) (the PayFlex API) |
| Order tracking        | [ORDER-TRACKING.md](order-tracking/ORDER-TRACKING.md) (Sipariş Takip: the order panel, WhatsApp entry, the ikas sync, DHL's Excel) · [DHL-API.md](order-tracking/DHL-API.md) (DHL's API: research, decisions, what is open) |
| Media & labels        | [IMAGE-MANAGEMENT.md](platform/IMAGE-MANAGEMENT.md) · [ZPL.md](rfid/ZPL.md) · [RFID-DEVICE-PRODUCT-IMAGE.md](rfid/RFID-DEVICE-PRODUCT-IMAGE.md) |
| POS, cash & cari      | [POS-SALES-SYSTEM.md](pos/POS-SALES-SYSTEM.md) · [VAULT-CASH-SYSTEM.md](pos/VAULT-CASH-SYSTEM.md) · [COUNTERPARTY-CURRENT-ACCOUNT.md](pos/COUNTERPARTY-CURRENT-ACCOUNT.md) · [VALUABLES-AND-VALUATION.md](pos/VALUABLES-AND-VALUATION.md) · [STOCK-PURCHASES.md](pos/STOCK-PURCHASES.md) |
| Price screens (TV)    | [PRICE-SCREENS.md](price-screens/PRICE-SCREENS.md)                                                           |
| Pricing               | [PRICING-MODES.md](PRICING-MODES.md) · [EXCHANGE-RATE-CONTRACT.md](exchange-rates/EXCHANGE-RATE-CONTRACT.md) |
| Product & billing     | [KUYUMSMART-CONTEXT.md](KUYUMSMART-CONTEXT.md) · [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md) |
| Rate limiting         | [RATE-LIMITING.md](platform/RATE-LIMITING.md)                                                                |
| Realtime              | [SSE-SCALING.md](platform/SSE-SCALING.md)                                                                    |
| Tenant isolation      | [TENANT-ISOLATION.md](platform/TENANT-ISOLATION.md) (the data scope, the tenant filter, tenant-owned tables) |

## Terminology

| Term                  | Meaning                                                           |
| --------------------- | ----------------------------------------------------------------- |
| **Karat**             | Product grade (`8K`, `14K`, `22K`)                                |
| **Purity**            | The field storing that grade (`Product.Purity`)                   |
| **Fineness**          | Decimal coefficient in formulas (`0.585`)                         |
| **Fineness mark (‰)** | Hallmark value in per-mille (`585`)                               |
| **PricingMode**       | `GramBased` (metal-weight formula) or `FixedCost` (cost + margin) |
| **ShortCode**         | Sqids-encoded URL-safe id for QR product links                    |
| **Pure / nominal weight** | `NetWeight × fineness` — the metal inside the piece, as against the scale reading |
| **Valuation has**     | `NetWeight × (fineness + Workmanship)` — what a fiş counts the piece at (`ProductCost`) |

## Stack

.NET 10 Minimal API · Clean Architecture (dependencies inward; Infrastructure implements Application
interfaces) · EF Core / SQL Server · MediatR · Serilog · HybridCache · Hangfire (AI Studio renders +
credit-lot expiry; `/hangfire`).

Angular 22 (standalone, zoneless, signals) · PrimeNG 22 · Tailwind v4 · Transloco (tr/en/de) · Orval
client · ApexCharts behind `ChartCard` via dynamic `import()`.

AWS S3 + CloudFront (OAC, signed URLs) · health checks `/healthz` (all checks), `/readyz` (ready-tagged:
database, s3). `/healthz` also runs `label-pdf`, which reports **Degraded** when QuestPDF's native libraries
(`QuestPdfSkia.dll`, `qpdf.dll`) don't load or the label typeface is missing — open it right after a deploy.
QuestPDF's licence is set, and the typeface registered, on first use (`QuestPdfRuntime`), not at startup, so
missing natives fail PDF labels only, never the boot. Labels and demo invoices are set in **Liberation Sans**
(SIL OFL, Arial's exact metrics), embedded in `Infrastructure` from `Services/Pdf/Fonts`: QuestPDF ≥ 2026.9
stops a document on a family the host lacks, and Arial is on a Windows server and on no Linux one. System
fonts stay on only as the glyph fallback (an Arabic or emoji buyer name on a demo invoice): a host with no
font for it refuses that PDF — install fonts on a Linux host. The typeface itself is never read from the host.
`/healthz` also runs `rate-feed`, untagged like `label-pdf`: prices still flow without the watcher, so it must
never pull the API out of `/readyz`. Both probes are anonymous and answer one word; each check's own account is
SuperAdmin-only, at `GET /api/SystemHealth`, read on the platform Dashboard (`/platform/dashboard`). Checks run
on each request, never in the background.

> **SixLabors.ImageSharp Community licence expires 2027-08-17** (`ctm_01krt8as09p4p1mzt86132m5xn`).
> Upgrade to Commercial above $1M annual gross.

## Domain

```
BaseEntity<T>                      → Id
  └── BaseAuditableEntity<T>       → + Created/By, LastModified/By
        └── FullAuditableEntity<T> → + IsDeleted, DeletedAt, DeletedBy
```

`ITenantEntity` (`int TenantId`) marks tenant-owned entities; `IMayBelongToTenant` (`int?`) is for User,
since SuperAdmin has none. `IUser` is the domain user contract that keeps Identity out of Domain.

**Result pattern** — business operations return `Result` / `Result<T>`, never exceptions. Errors are
`static readonly` in `{Entity}Errors.cs`, coded `{Entity}.{Feature}.{ErrorType}`. `DeveloperMessage` is
always English (the `ILocalizer` fallback); user-facing strings live in `AppTranslations.{tr|en|de}.json`
keyed by `Error.Code`.

> `Conflict` (409) is a **state** conflict. `PaymentRequired` (402) is a **quota/balance** shortfall the
> caller can fix by topping up. Don't reuse one for the other.

### Things that will bite

- **`ProductState.Deleted` sets `TrashedAt` but leaves `IsDeleted` false.** Only after 30 days or a manual
  permanent delete does `IsDeleted` flip and the query filter hide it. States: `Draft` `Active` `Archived`
  `Deleted` `Sold`.
- **`Product.Code` is bounded by `ProductCodeRules` (Domain), 3–9 chars** — the single source for the
  column width, the validators and the search-fragment cap. `core/constants/product-code.constants.ts`
  mirrors it by hand (Orval emits types, not value constants), so **change the Domain class first**.
- **`KaratFineness` holds only EF-LINQ-safe members.** Runtime helpers (`GetFineness()`,
  `GetDisplayString()`) are in `KaratExtensions` — call them after materializing, never inside an EF
  expression. Gold `Karat8`–`Karat24`, silver `Silver800`–`Silver999`; a FixedCost piece has no karat (`Product.Purity` is null).
- **`ProductImageVariant`** (`Small` `Medium` `Large` `Source`) is the single source of truth for S3 key
  suffixes via `Suffix()`. `TryParseServable()` **rejects `Source`** — the archival master is never served.
- **The sale stamp is denormalized on purpose** (`SoldPrice`, `SoldAt`, `SoldByUserId`,
  `SoldByUserFullName`, `SoldFineValue`). Written by `Product.MarkSold` and cleared by
  `ClearSaleStamp`. A piece is sold only on a fiş (the till, or the product screen's quick sale, which
  sends one); the product form can neither sell nor un-sell. Undone only by that sale's own undo —
  cancelling the fiş, or `MarkAsAvailableCommand` for a piece marked sold before every sale had one.
  A receipt should not change when the account does. **The stamp is a copy for the product screens and
  the stock report's selling rate; no figure of sales reads it** — see Reports.
- **`SoldFineValue` is the has the sale counted the piece at**, sealed by `MarkSold` from that card
  through `ProductCost` and never recomputed — the sold-side twin of the figure a fiş writes on its
  leg, and the same call. Its register is `MetalType`; there is no second column, because that is
  where the fiş-sealed figure's register is read from too. A price correction on an already-sold row
  (`CorrectSalePrice`) deliberately does not re-seal. **Confidential** — it spends işçilik, so
  `ProductConfidentiality` withholds it wherever it withholds `FineCost`.
- **A sold piece's `MetalType` and `PricingMode` are frozen** (`SoldPieceValuationLock`, returning
  `Product.SaleCustody.SealedValuationBasis`). Both seals are bare has figures and the reports read the
  register live off the card, so freezing it is what makes that live read equivalent to a sealed one:
  retyping a sold gold piece as silver printed its has in the other register, and moving it to
  `FixedCost` dropped the figure out of both while `UnvaluedSaleCount` still read the sale as valued.
  Correct a mistyped register by putting the piece back in stock — which clears the stamp, the seal and
  the register together — and selling it again.
- **`HasDefaultValue(true)` on a `bool` makes `false` the sentinel**, so EF drops it from the INSERT
  and the row can never be created with the non-default value. Let the C# initializer carry the
  default instead.
- **`TenantSettings` is a dedicated 1:1 table.** Never add settings columns to `Tenant`.
- **`Tenant.IsVip` bypasses subscription status enforcement in middleware only** — numeric limits and
  module gating still apply.

## Application

### Pipeline (ordered)

Logging → Validation → TenantValidation → SortValidation → RateLock → Performance → Caching → CacheInvalidation.
Module gating is not a behaviour: every endpoint group declares `IEndpointGroup.RequiredModule`
(default `Core`) and `ModuleGateEndpointFilter` enforces it before any handler runs.
Unhandled exceptions are caught by `GlobalExceptionHandler` (`IExceptionHandler`), not a behaviour.

| Marker               | Effect                                              |
| -------------------- | --------------------------------------------------- |
| `ICacheableQuery`    | Caches the query (`CacheKey`, `Tags`, `Expiration`) |
| `ICacheInvalidating` | Drops tags after the command succeeds               |
| `ITenantScoped`      | Refused for any caller without a `TenantId`, the SuperAdmin included + automatic cache-key prefixing |
| `IOpenToSuperAdmin`  | With `ITenantScoped`: also answers a SuperAdmin who stands in no tenant; the handler owns what "no tenant" means |
| `IRateLocked`        | Pins the request to its rate lock's rate copy before the handler runs; never with `ICacheableQuery` |

> **`ITenantScoped` goes on the command/query, never the handler.** Behaviours inspect the request type,
> so a marked handler compiles, runs, and silently skips tenant scoping.

> **`TenantId!.Value` is safe behind `ITenantScoped`, and only there.** `TenantValidationBehaviour` refuses the
> request with `Tenant.Access.MissingContext` (403) for every caller without a tenant — a SuperAdmin too, unless the
> request also declares `IOpenToSuperAdmin`. Those requests are pinned by name in `TenantValidationBehaviourTests`;
> their handlers read the tenant id only on the branch a SuperAdmin does not take, and say for themselves how they
> stay inside one tenant.

### Multi-step atomic writes

Use `dbContext.ExecuteInTransactionAsync<T>(...)`, never a hand-rolled `CreateExecutionStrategy()` +
`BeginTransactionAsync` — EF rejects a user-initiated transaction that isn't retry-aware. It clears the
change tracker between retries and commits only on a successful `Result<T>`.

### Tenant provisioning

`TenantProvisioningService` creates **Tenant → TenantSettings → admin user → first Store → Subscription →
optional welcome credit** in one transaction, so a tenant never exists without a subscription. Entered by
`RegisterUserCommand` (self-service, always a Monthly trial) and `CreateTenantCommand` (SuperAdmin,
explicit plan).

> Self-service registration is **off** — `Registration:Enabled=false` returns 403; onboarding is
> sales-led. Flip that plus `environment.registrationEnabled` to reopen it without code changes.

### Reports

Two cacheable, tenant-scoped queries with an optional `StoreId`. Thresholds:
[DASHBOARD-THRESHOLDS.md](DASHBOARD-THRESHOLDS.md).

- **`GetTenantReportQuery`** (30 min) — inventory: active products by purity/category/store, four shelf-age
  bands, the twenty oldest products, a sparse daily intake series. Store distribution only when `StoreId`
  is null.
- **`GetSalesReportQuery`** (15 min) — sales: 24-month trend, four month × dimension cross-tabs, daily
  grain, all-time records, the three pulse periods by category/purity/seller/store, hour-of-day. Seven
  `GROUP BY` round trips. **Revenue is the fiş line's total, summed in the tenant's own currency only** —
  a sale on a fiş written in another is counted per day (`SalesDayDto.OtherCurrencySaleCount`) and never converted. **`AsOf`**
  reads the whole response as of the end of a day that has ended; today or later reads live.
- **`GetSoldItemsQuery`** (uncached, paged) — the same sales one line at a time, for the list under the
  figures. Sorted by time, weight, amount or seller only: the name and the hallmark it prints are filled in
  after paging (a coin's karat, a valuable's label), so SQL cannot order by what the reader sees.
- **`GetInvoicePulseQuery`** (uncached) — invoices issued today / this week / this month, one a sale,
  on the same three windows, `AsOf` included.

Rules both hold to:

- **A sale is a goods line on a completed fiş, and nothing else is one** — said once, in `SoldLines`, for
  the sales report and the sold-items list: a barcoded piece or a valuable out of the drawer (a çeyrek,
  gram altın, a silver bar). The lira a hurda alımı hands over is an item line too and is money; a cancelled fiş
  sold nothing. So these two, the Gün Sonu summary, the earnings report and the invoices all count the
  same documents — never add a second reading of a sale (a product row's stamp) beside them.
- **A coin is counted by the piece, weighed metal by the line**; a coin's line carries no karat or name,
  so both come off the catalog (`SoldGoods`) — a çeyrek is its own row under "what sold" and 22 ayar
  under purity.
- **Stock is set beside shelf sales only.** Every row and day carries the barcoded part of its sales
  apart (`Shelf*`): the ranking's share against stock (`rankedSales`), the stock-flow chart
  (`shelfPoints`) and the average days to sell read that, or coins sold out of the drawer would read as
  the case emptying and every category as overstocked.
- **The stock report's selling rate still reads the product's own stamp**, filtered on `SoldAt`, never
  `State == Sold` — trash and restore move `State` without clearing the stamp.
- **A report day is a UTC calendar date — by the instant, never by the stamp.** Both daily series bucket
  on `DATEDIFF` from the epoch (`ReportWindows.EpochDay`). `.Year` / `.Month` / `.Day` on a
  `DateTimeOffset` translate to `DATEPART`, which reads the clock the row was stamped with, and so
  disagree with the UTC windows the same response is cut on: it compiles, it reads fine, and a sale rung
  up past local midnight lands on two different days. The client prints such a day through `toUtcDate`
  (`report-day.ts`), never the bare `YYYY-MM-DD` string, which Angular reads in the reader's own zone.
- **Two weight bases everywhere**: gross (scale reading, unrounded) and a metal figure rounded to 3, over
  the same product set so rows reconcile with totals. **One has, on both reports, reached from two sides.**
  The tenant report counts the case in the *valuation* has — `NetWeight × (fineness + Workmanship)`, one
  rule in `StockValuation` (`Application/Products/Common/`), mirroring
  `ProductCost.FineOf` in SQL and pinned against it by `StockValuationTests`. The sales report counts a
  sold line at the figure its *fiş sealed* — `SaleDocumentItem.FineValue`, in the fiş's own register.
  Read rather than recomputed, so an edit to a card cannot restate a closed
  sale (`SalesReportQueryTests`). A shelf piece therefore counts the same before and after it sells.
  `DailyAdded` reads `StockValuation` as well — the stock-flow chart draws it against the shelf part of
  the sold series, so the two bars in a pair have to be the same substance, pinned by
  `StockFlowPairingTests` (a tenant that takes in what it sells reads flat). `AssetsDto` reads it for its shelves and the request's own
  `ValuationBoard` for its drawers — one hasa dönüşüm çarpanı per valuable, plus the day's has rate, which
  is what the Kasa card and a transfer read (`Valuer.HoldingsBoardAsync`); a fiş never reads the tenant's rate.
- **Both reports state what they could not value, and never sum it as nought.**
  `TotalIncompleteProducts` counts the gram-priced actives with no metal, ayar, weight or işçilik on file;
  `UnvaluedSaleCount` counts the lines of a metal fiş nothing could value — a card nobody finished, a
  coin the catalog no longer carries. Neither is ever an addend. A fixed-cost piece is in neither: a watch carries no has by its nature.
- **24 buckets, 12 plotted** — the older 12 exist only as year-ago comparators. Every scalar total covers
  the displayed 12.
- **Sums of days, never averages** — cells carry `SumDays` (`EF.Functions.DateDiffDay`) and divide once at
  the end, by the shelf pieces; the mean of per-month means is not the mean. `(OccurredAt -
  Created).TotalDays` doesn't translate.
- **No localized text leaves the server** — the response is cached per tenant, not per language. Months
  travel as `{Year, Month}`, categories as `Category.Code`, coins as `GoldCoin.Code`.
- **Boundaries travel with the data** (`PeriodStarts`), comparisons are period-to-date. Everything buckets
  on UTC except `Hourly`, where the browser shifts it.
- **`CategoryDistribution` is not a pure stock breakdown** — sold-out categories are folded back in at
  `ProductCount = 0`, because an empty shelf against a live selling rate is *zero* months of cover.
  Consumers reading it as stock filter to `productCount > 0`.
- **`OldestProducts` carries `Created`, not an age** — a day count baked in at cache-write time would be
  the only stale number on the page.

**Indexes.** The sales report reads `SaleDocuments (TenantId, OccurredAt)` and `SaleDocumentItems
(SaleDocumentId)`, both covering: on 20.000 fişler its unbounded daily grouping read 958 + 838 pages
without the `INCLUDE` lists and 143 + 291 with them. It joins the product card for a category and a
shelf life only, and SQL Server drops that join from any grouping that reads neither.
`IX_Products_TenantId_SoldAt` (the stock report's selling rate) and `IX_Products_TenantId_Created` are
covering and filtered (`IS NOT NULL`).

> Verify with `SET STATISTICS IO ON` **and `QUOTED_IDENTIFIER ON`** — without it a session cannot use a
> filtered index at all and silently falls back to the scan. `sqlcmd` needs `-I`; `SqlClient` sets it.

> `Application.csproj` references `Microsoft.EntityFrameworkCore.SqlServer` for `EF.Functions.DateDiffDay`
> — a provider package in Application, on purpose.

## API

Endpoint groups implement `IEndpointGroup`; the class name becomes the prefix (`Products` →
`/api/Products`), overridable with `static virtual string? RoutePrefix`. `MapEndpoints()` auto-discovers.

- **Named static methods, never lambdas** — lambdas produce unusable OpenAPI operation names, which breaks
  the generated client.
- **OpenAPI metadata is the handler's XML doc comment**: the method name is the operationId, `<summary>` the
  summary, `<remarks>` the description. Handlers are `internal static` — the generator skips private ones, and
  the `Map*` overloads refuse them at startup. No `[EndpointSummary]` or `.With*` metadata calls.
- `[FromForm]` endpoints **must** call `.DisableAntiforgery()` — the app deliberately omits
  `UseAntiforgery()` (CSRF is handled by `SameSite=Lax`).
- Every endpoint ends `result.Match(Results.Ok, CustomResults.Problem)`.

Groups: `products` (incl. anonymous `/scan/{code}` and `/image/{shortCode}`, trash, labels, bulk ops),
`stores`, `users` (ASP.NET Identity's own routes are not mapped), `subscriptions`, `SubscriptionPlans`, `exchangerates`, `Reports`,
`tenantcategorysettings`, `settings`, `inventorystocks`, `TransferRequests`, `Notifications`, `Dashboard`,
`Tenants`, `CacheManagement`, `Impersonation`, `ShortCodes`, `ai-studio` (+ `/credits`, `/directions`,
`/inspirations`), `PriceScreens` (+ the TV's own `/screen/*`).

### Authorization

| Policy                             | Allowed                     |
| ---------------------------------- | --------------------------- |
| `SuperAdminPolicy`                 | SuperAdmin                  |
| `TenantAdminPolicy`                | TenantAdmin                 |
| `TenantAdminOrSuperAdminPolicy`    | + SuperAdmin                |
| `CanManageStorePolicy`             | TenantAdmin or StockOfficer |
| `CanManageStoreOrSuperAdminPolicy` | + SuperAdmin                |
| `AnyTenantRolePolicy`              | Any tenant role             |
| `PriceScreenPolicy`                | A paired TV — its own cookie scheme only, never a staff identity |

> **`StockOfficer` and `StoreStaff` are store-scoped, but the tenant filter does not narrow to a store** —
> enforce store ownership in the handler or they see the whole tenant.

> **A policy is a group-wide widen; check every handler under it first.** An `ITenantScoped` request is safe
> behind it: `TenantValidationBehaviour` answers a tenantless SuperAdmin 403 before the handler runs. The risk is
> in the two kinds it does not stop — a request that also declares `IOpenToSuperAdmin`, and one that is not
> `ITenantScoped` at all. There a SuperAdmin's request runs in the platform scope: the tenant filter reads no
> tenant's rows, `AcrossTenants()` reads every tenant's, and `currentUser.TenantId!.Value` throws. Such a handler
> decides what "no tenant" means; otherwise split per route — see AI Studio below.

### Rate limiting

Global budget of 300 req/min on every endpoint (per user, else per client network: an IPv4 address or an
IPv6 /64 — one subscriber holds a whole /64). Named policies (`RateLimitPolicies.*`) chain on top — both
must pass. Excess fails fast with **429** + localized `ProblemDetails`; no queuing anywhere. A signed-in
request's completion log carries `UserId` / `TenantId`; a refused (4xx) one also carries `ClientIp`, a
successful one no address at all. A 429 is raised to **Warning** — one event per request, so an attack makes
the log louder, not longer. Where OTLP export is configured, the `Microsoft.AspNetCore.RateLimiting` meter
counts rejections per policy.

| `RateLimitPolicies.` | Default / key         |
| -------------------- | --------------------- |
| `Login`              | 10 / min · IP         |
| `Register`           | 5 / hour · IP         |
| `PublicScan`         | 30 / min · IP         |
| ↳ `StaffScan` budget | 120 / min · **user** — a signed-in own-tenant read on the same policy |
| `PublicImage`        | 240 / min · IP        |
| `AiGeneration`       | 15 / min · **tenant** |
| `PasswordChange`     | 5 / 15 min · **user** — a signed-in account changing its own password |
| `PasswordReset`      | 10 / 10 min · **user** — an admin resetting another account's password |
| `PriceScreenCode`    | 10 / min · IP         |
| `PriceScreenClaim`   | 10 / min · **user**   |
| `IntegrationCredentials` | 5 / 10 min · **tenant** |
| `PlatformCredentials` | 10 / 10 min · **user** — a platform admin saving a tenant's PayFlex account |

Budgets live in the `RateLimiting` configuration section (`RateLimitingOptions`, validated at startup, read
once — restart to apply). Every limiter is a **token bucket** refilling one permit per
`Window / PermitLimit`: it is the only built-in shape whose rejection carries a meaningful `RetryAfter` (a
sliding window sets none; a fixed window reports the whole window), and it has no window edge to burst
across. `Retry-After` is that refill interval, rounded up to whole seconds.

`PasswordChange` is the only brake on guessing a password through the profile: a wrong current password does
not count towards Identity's lockout.

> **Per-IP limiters are only as trustworthy as `RemoteIpAddress`.** `X-Forwarded-For` is caller-supplied,
> so the forwarded-headers middleware is **skipped entirely** unless `KnownProxies`/`KnownNetworks` is
> populated — an empty allowlist would let a caller forge an IP per request and reset every limiter.
> `ForwardLimit = 1`. The allowlist alone is not sufficient; block direct access to the origin too.

## Frontend

```
core/     api (Orval, never hand-edited) · auth · interceptors · state · ui · i18n · theme ·
          layout · services · hardware · media · constants · utils · data (LookupData)
features/ products · transfers · inventory · ai-studio · stores · auth · admin · dashboard ·
          platform · user-profile · landing · home · price-screens
shared/   ui (one folder, barrel at index.ts) · forms · pipes · utils · types · constants
```

Path aliases `@core/*`, `@features/*`, `@shared/*`, `@environments/*`. **`shared/` is earned** — a
component with one consuming feature lives in that feature.

Rules and traps for writing Angular here live in `.claude/rules/frontend.md`, which loads automatically —
including the two bundle landmines (a lazy `*.routes.ts` must not import a barrel; an alias import binds
AOT and needs the barrel export).

| Pattern      | Implementation                                                                     |
| ------------ | ---------------------------------------------------------------------------------- |
| **Reads**    | `rxResource({ params, stream })`; `params` returning `undefined` fetches nothing    |
| **Commands** | `await lastValueFrom(service.method(...))` — a resource aborts on destroy and would cancel the write |
| Lazy tables  | `TableState<TDto>` provided per component — never hand-rolled paging/sorting/debounce |
| Forms        | Signal Forms everywhere; `SIGNAL_FORM` bundle + `submitToApi`                       |
| Translation  | `injectT()` → `t('key')`                                                            |
| Lookups      | `LookupData` (`@core/data`) owns categories, stores, tenant settings/users — never a second resource for the same endpoint |

Global stores: `SessionStore` (profile, roles, `isTenantAdmin()` / `canManageStore()`),
`SubscriptionStore` (status, accessLevel, daysRemaining), `NavigationStore`, `TransferAlertsStore`.

### Routes

Public: `/login` · `/register` (never matches while the flag is false) · `/landing` ·
`/product/:shortCode` (`/p/:shortCode` redirects) · `/kiosk` and `/tv` (no AppShell).

Behind `authGuard` + AppShell: `/home` · `/profile` · `/payment` · `/products` (+ `/trash`) ·
`/inventory` (+ `/:id`, `/qr-scan-start`, `/qr-scan/:id`) · `/transfers` (`transferRoleGuard`) ·
`/ai-studio` (+ `/library`, `/inspirations`) · `/marketplace/ikas` · `adminGuard /admin/*` ·
`superAdminGuard /platform/*`. The counter routes sit in one group behind `moduleGuard('Core')`, after the
plan-free ones, and `/marketplace` behind `moduleGuard('Marketplace')`; a refused session goes to
`SessionStore.landingPath`, never to `/home`.

> **An empty child path needs `pathMatch: 'full'` whenever a sibling exists.** Without it Angular matches
> it as a *prefix*, so its `canMatch` runs for `/parent/child` too — and a guard returning a `UrlTree`
> cancels the navigation and redirects instead of falling through to the sibling.

> **`/home` is a role branch, not a page.** TenantAdmin gets `TenantDashboard` behind a single `@defer`,
> so its chunk never reaches a StoreStaff cold load; everyone else gets quick-access tiles. The owner's
> long views are routes of their own — `/reports/sales`, `/reports/stock`, behind `adminGuard`.

### The dashboard

Three screens over **nine pure modules** — `stock-coverage.ts`, `stock-action.ts`, `todo-items.ts`,
`pulse-metrics.ts`, `period-report.ts`, `metals-traded.ts`, `stock-shares.ts`, `sales-calendar.ts`,
`report-day.ts` — which own every threshold, every date rule and the inventory-to-sales join, and are
unit-tested. **The components hold none of their own.** `sales-calendar.ts` knows no locale; wording lives in
`dashboard-format.ts` one layer up.

**One question a screen**, and `ReportScope` carries the store filter across all three:

- `/home` — `TodoStrip` (ranked, uncapped), then `PeriodPanel`: what happened today / this week / this
  month. The header's refresh reaches every period-scoped request through its `reload()`.
  **`?day=YYYY-MM-DD` is the same page as of a day that has ended** — that day, its week and its month
  up to it; today, a day to come or anything that is not a date reads live. `TodoStrip` is live only: it
  is what to do now, not what was true then.
- `/reports/sales` — `SalesPanel`: `RateStrip` **above** the twelve-month gate so a new tenant sees
  something true, then the year.
- `/reports/stock` — `StockReport`; its `SupplyTable` ranks on the same `computeCoverage` `TodoStrip`
  does, so the two can't disagree.

> **The panel reads one source: completed fişler.** Its sales blocks, its counter block
> (`GetSalesSummaryQuery`) and the earnings count the same documents, so the revenue at the top is the
> goods the counter block says left. The invoices block is the exception: it counts invoices issued in the
> period (`GetInvoicePulseQuery`, by `IssuedAt`) — online-order invoices with them when no store is picked,
> and a fiş's invoice even after the fiş is cancelled. The counter block is a different question of them —
> how the money arrived, and what the tenant took in as goods — not a different set of sales.

### API client

Orval generates one folder per tag from the backend OpenAPI document. Params are a single PascalCase
object — annotate it with its `Get*Params` type so a renamed backend field becomes a compile error.

> **Never hand-edit `core/api/`** — it runs with `clean: true`, so anything added there is wiped.
> Regenerate after any contract change; two terminals, backend listening first.

## Multi-tenancy

> For whose rows a unit of work reads (the data scope), the tenant filter, `AcrossTenants()` and the
> tenant-owned tables, see [TENANT-ISOLATION.md](platform/TENANT-ISOLATION.md).

Two named EF query filters on every query: `SoftDelete` (`IsDeleted = 0`) and `TenantFilter` (`TenantId =` the
data scope's tenant, one equality). A scope with no tenant, a SuperAdmin's included, reads no tenant's rows.
Interceptors set audit stamps and convert deletes to soft deletes; the context stamps a new row's `TenantId` from the
scope as the row is added, and saves nothing for work whose scope was never set.

> **Never hand-write `WHERE TenantId = X` or `WHERE IsDeleted = 0`** — you will double-filter. A platform read
> for one named tenant is the exception: `AcrossTenants()` or `WithinScope()` plus its `Where`.

> **Never trust a client-supplied tenant id.** `ICurrentUser.TenantId` comes from the auth claims and is null
> for SuperAdmin, whose request runs in the platform scope: it reads and writes another tenant's rows only
> where its handler says `AcrossTenants()`.

**A client-supplied tenant id may only narrow.** An optional `TenantId` filter parameter is a `Where` on
`WithinScope()`: a tenant's request still reads through its own filter, so asking for someone else's id gets
zero rows, and the platform gets the tenant it named. There is no `IsSuperAdmin` branch to get wrong.

### Naming a deleted user

`ApplicationUser` is soft-deleted, so `dbContext.Users` hides a departed colleague — and with them every
audit name, participant tag and seller row. Names are data the history needs, so they are still reported
with an `IsDeleted` flag the client marks.

`Application/Common/UserNames/UserNameExtensions.cs` is the **only** place allowed to lift that filter:
`ToUserRef` (the display-name rule as an EF expression) · `Format(...)` (same rule in memory, for SSE) ·
`ResolveAsync(ids)` → `UserNameLookup` · `DeletedIdsAsync(ids)` for surfaces whose label is a snapshot.

- `Enrich<T>` fills the seller's deleted flag on any DTO declaring `ISellerUserName` — **only the flag**.
  `SoldByUserFullName` is snapshotted at sale time, and overwriting it would rewrite what the receipt said.
- **Two steps, never a JOIN.** `IgnoreQueryFilters` is *query-level*, so lifting `SoftDelete` inside a list
  query would also lift it off the `Product` or `TransferRequest` being paged, leaking trashed rows to fix
  a missing name. Page first, resolve names against `Users` alone, read within the scope (`WithinScope()`).
- **Absence is not deletion.** An ID resolving to nothing yields a null name and `IsDeleted = false`, so
  the client renders a dash rather than an unexplained trash icon.

## Auth

Cookie-based ASP.NET Core Identity (`.KuyumSmart.Auth`, 7-day sliding). SecurityStamp revalidates every
3 min so password and role changes propagate fast. Dev cookies are `SameSite=None; Secure`, prod
`SameSite=Lax`; the frontend sends `withCredentials: true`. SuperAdmin impersonation rides a runtime claim
that survives revalidation. A paired TV holds a cookie of a second scheme, scoped to its own endpoints —
see [PRICE-SCREENS.md](price-screens/PRICE-SCREENS.md).

## Public product access

`GET /api/products/scan/{code}` takes a ShortCode or a CustomBarcode. A ShortCode encodes its piece's tenant,
and the piece is read in that tenant's scope (`InTenantAsync`); CustomBarcode requires auth. A product is
publicly visible when `IsPublic` **and** `TenantSettings.AllowPublicProducts` **and** `State` is Active or
Sold.

## Lifecycle, media and labels

**Trash** — delete sets `State=Deleted` + `TrashedAt`; restore within 30 days returns it to `Draft`;
permanent delete hard-deletes then cleans S3. **The DB transaction commits first**, so a failed image
delete cannot leave the row behind. Failed S3 deletes are accepted, not reclaimed — counted via
`StorageDeletionsFailed`.

**Images** — magic-byte validation → AutoOrient → metadata strip → four WebP variants → parallel S3
upload, served through CloudFront. One decode/encode core shared with AI Studio.

**Labels** — PDF (`/labels`, QuestPDF, Flag 94×14mm or Rfid 65×28mm) and ZPL (`/labels/zpl`, Zebra).
Printed: store name, product code, and the measurement trailing the code — omitted when the category
defines none, which `Product.MeasurementValue` already encodes as null, so no label path loads the
category. GramBased adds karat and gross weight. **No pricing ever reaches a label.**

## Background services

A hosted service or a Hangfire job has no data scope until it names one through `IDataScopeRunner`: a sweep
reads across tenants in `InPlatformAsync` with `AcrossTenants()`, a dispatcher queues a turn per tenant that runs
`InTenantAsync` — see [TENANT-ISOLATION.md](platform/TENANT-ISOLATION.md). `QrScanAutoCancelService` cancels QR
sessions idle over 1 hour, every 10 min. `BusinessMetricsService` (gauges, 180 s) is written but not registered:
its line in `OpenTelemetryExtensions` is commented out.

## Build & run

Commands, the verification bar, migrations, secrets and the prod topology are in `.claude/CLAUDE.md` —
not repeated here.

The request pipeline's order, and why each step sits where it does, is in `src/backend/Api/Program.cs`.
Angular builds into `src/backend/Api/wwwroot`.

## Subscriptions & AI Studio

One `Subscription` per tenant, bound to a DB-driven `SubscriptionPlan` (`TenantModules` flags — `Core`,
the counter, and `Marketplace`, the online orders; no price — a tenant's is said per period). Use `ISubscriptionLimitService` for
numeric limits; modules are gated per endpoint group (`IEndpointGroup.RequiredModule`) — never check
modules inside a handler. **Status is computed at runtime, never stored**, and enforced by
`SubscriptionStatusMiddleware`.

**AI Studio** turns a product photo into creative-direction-driven variations, sold through a prepaid
credit wallet. **Access needs both axes**: the plan's `Core` module (403 if missing — there is no separate
AI Studio module) *and* a positive credit balance (402 if empty). Domain in `Domain/AiStudio/`; renders on Hangfire behind the
`IAiImageProvider` seam.

Two audiences share it. Tenants create, edit and manage their own library. A SuperAdmin gets **read-only
reach**: `GET library` and `GET assets/{id}/download` sit on `CanManageStoreOrSuperAdminPolicy`, every
other route stays tenant-only, and from the library they curate the **Inspiration Gallery** — a
platform-owned showcase (`AiStudioInspiration`, deliberately **not** `ITenantEntity`) that tenants render
onto their own products. The source tenant is never disclosed.

> Everything else — pipeline, credits, providers, the gallery's isolation design — is in
> [AI-STUDIO-SYSTEM.md](ai-studio/AI-STUDIO-SYSTEM.md).
