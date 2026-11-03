---
paths:
  - "src/backend/**"
---

# Backend Rules (.NET 10 / Clean Architecture)

## Domain

Base class by need: `BaseEntity<T>` (id) → `BaseAuditableEntity<T>` (+ audit stamps) →
`FullAuditableEntity<T>` (+ soft delete). Tenant-owned entities also implement `ITenantEntity`
(`TenantId`); `IMayBelongToTenant` is for optional ownership (the accounts).

**Adding a table that holds a tenant's rows:** it carries `TenantId` and is an `ITenantEntity`, a child table
too. Every foreign key between two tenant tables is the pair `(TenantId, ParentId)` to the parent's `(TenantId, Id)`,
a reference (a store, a drawer, a customer) as much as a child's key to its parent, and never deletes `SetNull`.
`TenantOwnedTablesTests` derives the keys from the model and excuses only `KeysOutsideThePair`: the keys to an account,
and one held through another key. A new child also adds its key to `OwningKeys`, with its delete behaviour. A
migration adding the column to existing rows backfills it from the parent and fails, dropping nothing, on a row
with no parent.
→ [docs/platform/TENANT-ISOLATION.md](../../docs/platform/TENANT-ISOLATION.md)

**`TenantSettings` is a dedicated 1:1 table.** Never add settings columns to `Tenant`.

**Roles** live in `Domain/Common/Roles.cs`, mirrored in `src/angular/src/app/core/constants/app-roles.ts`.
**Keep both in sync.** `StockOfficer` and `StoreStaff` are store-scoped, but the tenant filter does not
narrow to a store, so **enforce store ownership in the handler**.

### Result & errors

Never throw for business logic. Return `Result` / `Result<T>` and convert at the endpoint with
`result.Match(Results.Ok, CustomResults.Problem)`.

Errors are `static readonly` (a factory method when a value is interpolated) in `{Entity}Errors.cs`,
coded `{Entity}.{Feature}.{ErrorType}`, and never created inline. **`DeveloperMessage` is always
English**: it is the `ILocalizer` fallback. User-facing text lives in `AppTranslations.*.json`, keyed by
`Error.Code`.

**Validator failures need nothing at the endpoint.** `ValidationBehaviour` groups them per property
under the C# name. `CustomResults` renames them to JSON paths (`Images[0].File` → `images[0].file`) at
the boundary.

**`Conflict` (409) vs `PaymentRequired` (402):** a state conflict (already exists, already processed,
`AiStudioErrors.AlreadyUpscaled`) vs a balance shortfall the caller can top up
(`CreditErrors.InsufficientBalance`).

---

## Application

**Pipeline order** (`Application/DependencyInjection.cs`): Logging → Validation → TenantValidation →
SortValidation → RateLock → Performance → Caching → CacheInvalidation.

- Caching prefixes the key with the data scope's tenant, not the session's, and skips a scope with none
  (a SuperAdmin's), since there is no tenant to prefix it with.
- RateLock pins an `IRateLocked` request to its lock's rate copy before any handler reads a rate, so
  such a request is never `ICacheableQuery`.
- Module gating is not a behaviour. It happens per endpoint group (see **API**).

**CQRS** — use the interfaces in `Application/Common/Interfaces/Messaging/`, **not** raw MediatR
`IRequest`. Command/Query + Handler share a file; the Validator gets its own `{Command}Validator.cs`
and may inject services (`localizer["Code"]`, `localizer.Format("Key", args)`).

> **`ITenantScoped` goes on the command/query, never the handler.** Behaviours inspect the request
> type, so a marked handler compiles, runs, and silently skips tenant scoping.

> **`ITenantScoped` is closed to anyone without a tenant, the SuperAdmin included.**
> `TenantValidationBehaviour` answers `Tenant.Access.MissingContext` (403) before the handler runs.
> A request a platform admin must reach without impersonating also declares `IOpenToSuperAdmin`. Its
> handler then decides which tenant it acts on: the one named on the request, the row's, or the whole
> platform on purpose. The SuperAdmin's request runs in the platform scope, where the tenant filter reads
> no tenant's rows, so that branch reads `WithinScope()` or `AcrossTenants()`. Each such request is pinned
> by name in `TenantValidationBehaviourTests`. Add one only by deliberate decision.

**Caching** — `ICacheableQuery` (`CacheKey`, `Expiration`, `Tags`) · `ICacheInvalidating` · default
TTL 30 min. `ITenantScoped` keys are auto-prefixed `t:{tenantId}:`. **Tags come from
`Application/Common/CacheTags.cs`**, never an inline string. → [docs/platform/CACHE-SYSTEM.md](../../docs/platform/CACHE-SYSTEM.md)

**Queries use the fluent helpers** in `Application/Common/Extensions/QueryableExtensions.cs`. Optional
filters go through `.WhereIf(...)`, never raw `if` blocks; it skips null or whitespace strings, null
structs and `false` bools.

- **Paging:** end with `ProjectToPagedAsync<TDto>(request)` (Mapster projection), or
  `PageByAsync(request)` after a manual `.Select()`. Never a bare `.ToListAsync()`.
- **Soft-delete overrides:** `.WithDeleted()`, `.OnlyDeleted()` (recycle bin), `.OnlyActive()`.

**A list sorts only by columns it declares.** A query that takes `OrderBy` overrides
`QueryParamsBase.SortableBy` with its `SortColumns` (client name → path), and `SortValidationBehaviour`
rejects anything else with a 400.

- **Never offer a role a column it may not read.** An order would rank what the payload withheld.
- `.OrderBy(request.OrderBy ?? "created desc", Sorts)` appends the row's `Id`, so pages form a total
  order. For a projection without `Id`, name its unique column
  (`OrderBy(sort, Sorts, nameof(Dto.ProductId))`).
- A sort written in LINQ ends with its own `ThenBy(x => x.Id)`.

**Search boxes** (`app-filter-panel`'s one term across several columns) must be answerable from an
index. `LIKE '%term%'` scans the tenant's rows on every keystroke; use a prefix match on an indexed
column, a derived one included (`InvoiceNumberSearch`: an ending is a prefix of the reversed number,
indexed beside `TenantId`), or a full-text index, and read the query plan. A Turkish name typed with or
without its marks finds the same row: the row keeps the name folded in a key of its own, collated
`Latin1_General_100_BIN2`, and the term goes through the same fold. Two folds exist, and they differ on
separators: `TextFolding.FoldDiacritics` drops case and marks; order tracking's `OrderSearchText.Compact`
drops them and every space and punctuation mark too, so "N, K, C" is "nkc". Seven lists are exempt: the
ikas list, since ikas searches on its side (`docs/marketplace/IKAS-INTEGRATION.md`); the order-tracking
list, a substring match on pre-folded columns of one tenant's orders, and its "Harflerle", a subsequence
`LIKE '%e%i%m%r%'` over each piece's sorted `LetterKey`, read from the tenant's range of its narrow
`(TenantId, LetterKey)` index; the order-tracking catalogue, one tenant's web-shop products, tens to a few
hundred; the WhatsApp customers, one tenant's customer records, searched the order list's way (all three in
`docs/order-tracking/ORDER-TRACKING.md`); the customer cards
(list, picker and balances: `WhereMatchesSearch`), searched the same way over one tenant's cards by the
pre-folded, binary-collated `Counterparty.NameSearchKey` the name index carries, where a term that
matches nothing reads 259–380 pages at 20,000 cards; the sale search (`SaleFilters`), one tenant's
fişler matched by their number as typed and by their customer's key; and the Kargolar list
(`DhlParcelFilter`), a substring of the pre-folded, binary-collated `DhlParcel.SearchKey` (recipient and
province) or a tracking number's end, both carried by the tab's index
`IX_DhlParcels_TenantId_WaitReason_ShippedOn` (`INCLUDE (SearchKey, TrackingNumber)`): the page's ids and
its count read the tenant's range of that tab there, then its rows by id. Measured on 1,023 parcels: 8–9
pages for the ids and 8–9 for the count, whether the term matches or not, plus 2 a row for the page's 25;
read as whole rows it scanned every tenant's parcels, 67 pages, even for a term that matched none.

---

## Infrastructure

Configurations are `IEntityTypeConfiguration<T>` in `Infrastructure/Data/Configurations/`.
Interceptors already handle audit stamps and soft-delete cascades. A new tenant row takes `TenantId` from the data
scope when it is added (`ApplicationDbContext`; none in the platform scope: a platform write of a tenant's row sets it).

> **Soft-delete and tenant filters are global.** The tenant filter is `TenantId =` the data scope's tenant,
> never `ICurrentUser`'s, and a scope with no tenant reads no tenant's rows. Never hand-write
> `WHERE IsDeleted = 0` or `WHERE TenantId = X`; the one exception is a platform read for a named tenant,
> `AcrossTenants()` or `WithinScope()` plus its `Where`. Never `IgnoreQueryFilters()`: soft delete lifts
> through `WithDeleted()` / `OnlyDeleted()`, the tenant filter through `AcrossTenants()` (platform scope
> only), and `TenancyArchitectureTests` fails on any other lift.
> → [docs/platform/TENANT-ISOLATION.md](../../docs/platform/TENANT-ISOLATION.md)

**Background services:** each unit of work runs through `IDataScopeRunner`. Use `InPlatformAsync` +
`AcrossTenants()` for a read across tenants and `InTenantAsync` for one tenant's work, never `.IgnoreQueryFilters()`.
A file that opens a platform scope adds itself, with its reason, to `TenancyArchitectureTests.PlatformScopeOpeners`;
a member that opens, sets or names a tenant's scope, or hands a tenant to a service that opens one, adds itself, with
where its tenant comes from, to `TenantScopeOpeners`: a claim, a row the work holds, or a tenant a SuperAdmin's request
names; never a tenant id a tenant user sends. The two anonymous ShortCode routes take the tenant a caller-supplied
ShortCode decodes to, which is obfuscation, not a secret: no new path joins them.
Wrap each sweep in try/catch + `ILogger`. References: `QrScanAutoCancelService`, `OrderTrackingSyncJob`.

**Hangfire jobs are enqueued and registered by their concrete type, never an interface.** On an
interface, `[AutomaticRetry]` / `[DisableConcurrentExecution]` silently do nothing. A render then
retries ten times and a sweep runs twice. Recurring jobs are registered by `RecurringJobsKeeper`.

---

## API

Endpoint groups implement `IEndpointGroup` (`Api/Common/IEndpointGroup.cs`) and are auto-discovered.
The class name is the URL prefix (`Products` → `/api/Products`); override with
`static virtual string? RoutePrefix`. Handlers are **named methods, never lambdas**, because the
method name is the client's operation name.

**OpenAPI metadata is the handler's XML doc comment** (.NET 10 source generator):

- **operationId = method name.** Name it for the client (`GetExchangeRateStatus`, not `GetStatus`).
- **Handlers are `internal static`.** The generator skips private members silently, and the `Map*`
  overloads in `EndpointRouteBuilderExtensions` refuse them at startup.
- `<summary>` (one line) → summary · `<remarks>` → description · `<returns>` → the 200's description.
- `<remarks>` is published, so rationale goes in `//` comments inside the body.
- Never `[EndpointSummary]` / `[EndpointDescription]` / `.WithSummary()` / `.WithDescription()` /
  `.WithName()`. The XML comment silently overwrites them.
- On request/response types only `<summary>` reaches the schema.
- Keep `&`, `<`, `>` out of published text: the raw XML ships, so `&amp;` appears literally.
- **A query value with its own shape is an `IParsable<T>`** (`DayRange`: `?Periods=2026-09-29/2026-10-01`),
  published as a string via `OpenApiExtensions.DescribeParsableAsText`.

**Every group belongs to a plan module** — `static virtual TenantModules RequiredModule`.

- The default is `Core`, so a new group is gated without anyone remembering to.
- `ModuleGateEndpointFilter` returns 403 when the tenant's plan lacks the module. A SuperAdmin (no
  `TenantId`) and `.AllowAnonymous()` endpoints pass.
- The filter and the menu's profile both ask `SubscriptionStatusDto.EffectiveModules()`. **A VIP gets
  its plan's modules**: VIP lifts the access level, never what the plan includes.
- `None` is only for the account itself (users, notifications, subscription, platform tooling) and the
  invoicing settings every module shares. `Stores` is `None` for reads only; its writes sit in a
  sub-group gated `Core`.
- `Marketplace` is for the online orders, `OrderTracking` for the order panel, and both
  (`Marketplace | OrderTracking`) for the ikas connection they share. A group naming several opens to a
  plan with any of them.
- A new module needs its error in `ModuleAccess.NotEnabled`; a test fails until it has one.
- **Never check modules inside a handler.**

**Authorization** — named constants from `SecurityExtensions`, never inline role strings:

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

**Rate limiting** — a global token-bucket budget covers every endpoint. Add a named
`RateLimitPolicies` policy to any endpoint that is anonymous, handles credentials, sends email, or
spends credit. Read `HttpContext.GetClientNetwork()` / `GetClientIp()`, never `RemoteIpAddress`.
→ [docs/platform/RATE-LIMITING.md](../../docs/platform/RATE-LIMITING.md)

> **`[FromForm]` endpoints must call `.DisableAntiforgery()`**, or the app throws at startup.
> KuyumSmart deliberately omits `UseAntiforgery()`; `SameSite=Lax` cookies handle CSRF.

Angular builds to `src/backend/Api/wwwroot`, served via StaticFiles with an `index.html` fallback.

---

## Security & subscriptions

**Auth:** ASP.NET Core Identity with cookies (`.KuyumSmart.Auth`, 7-day sliding).

- The SecurityStamp is revalidated every 3 min.
- Cookies are `SameSite=None; Secure` in dev and `SameSite=Lax` in prod.
- Impersonation rides a runtime claim that survives revalidation.

→ [docs/auth/COOKIE-AUTH-MIGRATION.md](../../docs/auth/COOKIE-AUTH-MIGRATION.md),
[docs/auth/IMPERSONATION.md](../../docs/auth/IMPERSONATION.md)

**Subscriptions:** one `Subscription` per tenant, bound to a DB-driven `SubscriptionPlan`.

- A plan holds `TenantModules` flags: `Core` (the counter), `Marketplace` (the online orders) and
  `OrderTracking` (the order panel). A plan is any of them.
- A plan has **no price**. The amount is typed per period (`RecordPaymentCommand.Amount`).
- Numeric limits go through `ISubscriptionLimitService`.
- Status (`Active`/`Overdue`/`Suspended`/`Inactive`) is **computed at runtime, never stored**, and
  enforced by `SubscriptionStatusMiddleware`.

→ [docs/SUBSCRIPTION-BILLING-SYSTEM.md](../../docs/SUBSCRIPTION-BILLING-SYSTEM.md)

---

## Conventions

- **Entities** PascalCase singular (`Product`); **DTOs** suffixed by purpose (`ProductDto`,
  `CreateProductRequest`). **Strings:** init `= string.Empty;` or configure in EF.
- **Decimal precision:**
  - Money: `HasPrecision(18, 2)`.
  - Weighed grams: `(9, 2)`. A scale reads 2 decimals, **never 3**.
  - Rates and a sale line's `UnitPrice`: `(18, 4)`. A lira on a dollar fiş is $0,0243.
  - Computed fine-metal (has) grams: `(12, 3)`. Reference: `SaleDocument.PureGoldOut`.
  - Screens still print has at 2 decimals (`formatGrams`, `gram` pipe), so a printed column can sit
    0,01 off its printed total.
- **Indexes:** never a standalone `HasIndex(e => e.TenantId)`: `EntityIndexConventions` adds one wherever no key
  or unfiltered index already leads with `TenantId`. Nothing adds an `IsDeleted` index; declare one only for a
  statement measured to read more without it, and name the statement. Do add explicit unique/composite ones, e.g.
  `HasIndex(...).HasFilter("[Status] = 1").IsUnique()`. Index reads on a database: `tools/index-usage/`.
- **Enum default:** with `HasDefaultValue(MyEnum.NonZero)`, also call `.HasSentinel(MyEnum.NonZero)`.
