---
paths:
  - "src/backend/**"
---

# Backend rules

## Domain

- `IMayBelongToTenant` is only for optional ownership (the accounts); every other table holding a tenant's rows is an
  `ITenantEntity`.
- A new child table adds its key to `OwningKeys` in `TenantOwnedTablesTests`, with its delete behaviour. A migration
  adding `TenantId` to existing rows backfills it from the parent and fails, dropping nothing, on a row with no
  parent (`docs/platform/TENANT-ISOLATION.md`).
- `TenantSettings` is a dedicated 1:1 table: never add settings columns to `Tenant`.
- Roles live in `Domain/Common/Roles.cs`, mirrored in `src/angular/src/app/core/constants/app-roles.ts`: keep both in
  sync. `StockOfficer` and `StoreStaff` are store-scoped but the tenant filter does not narrow to a store, so the
  handler enforces store ownership.

### Result & errors

- Never throw for business logic: return `Result` / `Result<T>` and answer with
  `result.Match(Results.Ok, CustomResults.Problem)`; a validator failure needs nothing at the endpoint.
- Errors are `static readonly` (a factory method when a value is interpolated) in `{Entity}Errors.cs`, coded
  `{Entity}.{Feature}.{ErrorType}`, never created inline. `DeveloperMessage` is always English (the `ILocalizer`
  fallback).
- `Conflict` (409) is a state conflict (already exists, already processed, `AiStudioErrors.AlreadyUpscaled`);
  `PaymentRequired` (402) is a balance shortfall the caller can top up (`CreditErrors.InsufficientBalance`).

---

## Application

- Use the request interfaces in `Application/Common/Interfaces/Messaging/`, not raw MediatR `IRequest`. A validator
  may inject services (`localizer["Code"]`, `localizer.Format("Key", args)`).
- **`ITenantScoped` goes on the command/query, never the handler**: behaviours inspect the request type, so a marked
  handler silently skips tenant scoping.
- **`IOpenToSuperAdmin` only by deliberate decision**; its handler reads `WithinScope()` or `AcrossTenants()`.
- An `IRateLocked` request is never `ICacheableQuery` (RateLock pins its rate copy before any handler reads a rate).
- Caching: a cacheable query is `ICacheableQuery`; a command that changes what it cached is `ICacheInvalidating` with
  the same tags. Tags come from `Application/Common/CacheTags.cs`, never an inline string
  (`docs/platform/CACHE-SYSTEM.md`).

**Queries** use the helpers in `Application/Common/Extensions/QueryableExtensions.cs`:

- Optional filters go through `.WhereIf(...)`, never raw `if` blocks.
- Paging ends with `ProjectToPagedAsync<TDto>(request)`, or `PageByAsync(request)` after a manual `.Select()`; never a
  bare `.ToListAsync()`.
- Soft delete lifts only through `.WithDeleted()`, `.OnlyDeleted()` (recycle bin), `.OnlyActive()`.

**A list sorts only by columns it declares**: a query that takes `OrderBy` overrides `QueryParamsBase.SortableBy`
with its `SortColumns` (client name → path).

- Never offer a role a column it may not read: an order would rank what the payload withheld.
- `.OrderBy(request.OrderBy ?? "created desc", Sorts)` appends the row's `Id`; a projection without `Id` names its
  unique column (`OrderBy(sort, Sorts, nameof(Dto.ProductId))`). A sort written in LINQ ends with its own
  `ThenBy(x => x.Id)`.

**Search boxes** (`app-filter-panel`'s one term across several columns) must be answerable from an index: never
`LIKE '%term%'`. Use a prefix match on an indexed column, a derived one included (`InvoiceNumberSearch`: an ending
is a prefix of the reversed number, indexed beside `TenantId`), or a full-text index, and read the query plan. A
Turkish name typed with or without its marks finds the same row: the row keeps the name folded in a key of its own,
collated `Latin1_General_100_BIN2`, and the term goes through the same fold (`TextFolding.FoldDiacritics`; order
tracking's `OrderSearchText.Compact` also drops spaces and punctuation). A list that deliberately breaks this says
why, with its measured plan, in its feature doc (as `docs/order-tracking/ORDER-TRACKING.md` does).

**Subscriptions** → read `docs/SUBSCRIPTION-BILLING-SYSTEM.md` first: status is computed, never stored; a plan has no
price (the amount is typed per period, `RecordPaymentCommand.Amount`); numeric limits go through
`ISubscriptionLimitService`.

---

## Infrastructure

- Interceptors set audit stamps and cascade soft deletes, and a new tenant row takes `TenantId` from the data scope
  (`ApplicationDbContext`); only a platform-scope write of a tenant's row sets it itself.
- Soft-delete and tenant filters are global: never hand-write `WHERE IsDeleted = 0` or `WHERE TenantId = X`. The one
  exception is a platform read for a named tenant: `AcrossTenants()` or `WithinScope()` plus its `Where`
  (`docs/platform/TENANT-ISOLATION.md`).
- Background work runs each unit through `IDataScopeRunner`: `InPlatformAsync` + `AcrossTenants()` for a read across
  tenants, `InTenantAsync` for one tenant's work. Wrap each sweep in try/catch + `ILogger` (`QrScanAutoCancelService`,
  `OrderTrackingSyncJob`).
- The two anonymous ShortCode routes take the tenant a caller-supplied ShortCode decodes to (obfuscation, not a
  secret): no new path joins them.
- Hangfire jobs are enqueued and registered by their concrete type, never an interface: on an interface
  `[AutomaticRetry]` / `[DisableConcurrentExecution]` silently do nothing. Recurring jobs are registered by
  `RecurringJobsKeeper`.

---

## API

- Handlers are named `internal static` methods, never lambdas or private (the OpenAPI generator skips private ones
  silently); the method name is the operationId, so name it for the client (`GetExchangeRateStatus`, not `GetStatus`).
- OpenAPI text is the handler's XML doc comment. Never `[EndpointSummary]` / `[EndpointDescription]` /
  `.WithSummary()` / `.WithDescription()` / `.WithName()`: the XML comment silently overwrites them.
- `<remarks>` is published, so rationale goes in `//` comments; on request/response types only `<summary>` reaches the
  schema; keep `&`, `<`, `>` out of published text (`&amp;` ships literally).
- A query value with its own shape is an `IParsable<T>` (`DayRange`: `?Periods=2026-09-29/2026-10-01`), published as a
  string via `OpenApiExtensions.DescribeParsableAsText`.

**Plan modules**: every group has `static virtual TenantModules RequiredModule` (`Core` by default), gated by
`ModuleGateEndpointFilter`. Never check modules inside a handler. A group naming several modules
(`Marketplace | OrderTracking`) opens to a plan with any of them (`docs/SUBSCRIPTION-BILLING-SYSTEM.md`).

**Authorization**: named constants from `SecurityExtensions`, never inline role strings.

| Policy                             | Allowed                              | Use for                                            |
| ---------------------------------- | ------------------------------------ | -------------------------------------------------- |
| `.RequireAuthorization()`          | any authenticated user               | read-only, all roles                               |
| `TenantAdminPolicy`                | `TenantAdmin`                        | tenant write operations                            |
| `TenantAdminOrSuperAdminPolicy`    | + `SuperAdmin`                       | trash, restore, bulk ops                           |
| `CanManageStorePolicy`             | `TenantAdmin` or `StockOfficer`      | inventory/transfer writes                          |
| `CanManageStoreOrSuperAdminPolicy` | + `SuperAdmin`                       | store-scoped ops admins must reach                 |
| `AnyTenantRolePolicy`              | any tenant role (incl. `StoreStaff`) | all store personnel — enforce ownership in handler |
| `SuperAdminPolicy`                 | `SuperAdmin`                         | platform admin ops                                 |
| `.AllowAnonymous()`                | anyone                               | public endpoints (scan)                            |

**Rate limiting**: an endpoint that is anonymous, handles credentials, sends email or spends credit takes a named
`RateLimitPolicies` policy. Read `HttpContext.GetClientNetwork()` / `GetClientIp()`, never `RemoteIpAddress`
(`docs/platform/RATE-LIMITING.md`).

**`[FromForm]` endpoints call `.DisableAntiforgery()`**, or the app throws at startup. KuyumSmart deliberately omits
`UseAntiforgery()` (`SameSite=Lax` cookies handle CSRF).

---

## Conventions

- Decimal precision: money `(18, 2)`; weighed grams `(9, 2)`, never 3 decimals; rates and a sale line's `UnitPrice`
  `(18, 4)`; computed fine-metal (has) grams `(12, 3)`.
  Screens print has at 2 decimals, so a printed column may sit 0,01 off its printed total — by design, not a bug.
- Never a standalone `HasIndex(e => e.TenantId)`: `EntityIndexConventions` adds one wherever no key or unfiltered
  index already leads with `TenantId`. Nothing adds an `IsDeleted` index; declare one only for a statement measured
  to read more without it, and name the statement (index reads: `tools/index-usage/`).
- With `HasDefaultValue(MyEnum.NonZero)`, also call `.HasSentinel(MyEnum.NonZero)` (otherwise only a log warning).
