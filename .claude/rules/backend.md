---
paths:
  - "src/backend/**"
---

# Backend Rules (.NET 10 / Clean Architecture)

## Domain

Pick the base class by what you need: `BaseEntity<T>` (id) → `BaseAuditableEntity<T>` (+ audit
stamps) → `FullAuditableEntity<T>` (+ soft delete). Tenant-owned entities also implement
`ITenantEntity` (denormalized `TenantId` column); `IMayBelongToTenant` is for optional ownership.

**`TenantSettings` is a dedicated 1:1 table.** Never add settings columns to `Tenant` itself.

**Roles** live in `Domain/Common/Roles.cs` and are mirrored in
`src/angular/src/app/core/constants/app-roles.ts` — **keep both in sync**. `StockOfficer` and
`StoreStaff` are store-scoped: the tenant filter does **not** narrow to a store, so **enforce store
ownership in the handler** or they see the whole tenant.

### Result & errors

Never throw for business logic — return `Result` / `Result<T>`, and convert at the endpoint with
`result.Match(Results.Ok, CustomResults.Problem)`.

Never create errors inline. Define them `static readonly` (or a factory method when a value is
interpolated) in `{Entity}Errors.cs`, coded `{Entity}.{Feature}.{ErrorType}`. **`DeveloperMessage`
is always English** — it is the `ILocalizer` fallback; the user-facing strings live in
`AppTranslations.*.json` keyed by `Error.Code`, with `{0}` args substituted by `ILocalizer`.

**Validator failures need nothing at the endpoint.** `ValidationBehaviour` turns them into
`Error.FieldValidation`, grouping every failed rule for a property into one array — keyed by the C#
property name, as the validator wrote it. `CustomResults` renames those to JSON paths
(`Images[0].File` → `images[0].file`) on the way out, so the rename happens once, at the boundary,
and the Application layer keeps no opinion about how the client spells things.

**`Error.Conflict` vs `Error.PaymentRequired`** — both say "the request is fine but can't proceed,"
for different reasons. `Conflict` (409) is a state conflict: already exists, already processed,
current state incompatible (`AiStudioErrors.AlreadyUpscaled` — a 4K master can't be upscaled twice).
`PaymentRequired` (402) is a quota/balance shortfall the caller can fix by topping up
(`CreditErrors.InsufficientBalance`). Don't reuse `Conflict` for the latter just because both are 4xx.

---

## Application

**Pipeline order** (`Application/DependencyInjection.cs`): Logging → Validation → TenantValidation →
SortValidation → RateLock → Performance → Caching → CacheInvalidation. Caching skips a shopless SuperAdmin (no TenantId to
prefix the key), who reaches only an `IOpenToSuperAdmin` request. RateLock pins a request that carries a rate lock (`IRateLocked`, on the request) to that lock's rate
copy before any handler reads a rate; such a request is never `ICacheableQuery`.
Module gating is not a behaviour — it happens per endpoint group, see **API** below.

**CQRS** — use the custom interfaces in `Application/Common/Interfaces/Messaging/`, **not** raw
MediatR `IRequest`. Command/Query + Handler go in the **same file**; the Validator in a **separate**
`{Command}Validator.cs`. Validators may inject services; use `localizer["Code"]` and
`localizer.Format("Key", args)` for messages.

> **`ITenantScoped` goes on the command/query, never the handler.** Behaviours inspect the _request_
> type at runtime — a handler marked instead compiles, runs, and silently skips tenant scoping.

> **`ITenantScoped` is closed to anyone without a shop — the SuperAdmin included.**
> `TenantValidationBehaviour` answers them `Tenant.Access.MissingContext` (403) before the handler runs,
> which is what makes `TenantId!.Value`, the tenant filter and the row stamp safe behind it. A request a
> platform admin must reach without impersonating also declares `IOpenToSuperAdmin`, and its handler then
> owns what "no shop" means: the tenant named on the request, the tenant of the row it was handed, or a
> read that is the whole platform's on purpose. Every such request is pinned by name in
> `TenantValidationBehaviourTests` — the list grows only when someone decides it should.

**Caching** — `ICacheableQuery` (`CacheKey`, `Expiration`, `Tags`) · `ICacheInvalidating` · default
TTL 30 min. `ITenantScoped` queries get auto-prefixed keys `t:{tenantId}:{key}`. **Always use the
constants in `Application/Common/CacheTags.cs`** — never an inline tag string; add the constant first
for a new cacheable aggregate. Mapster does entity → DTO.
→ **[docs/platform/CACHE-SYSTEM.md](../../docs/platform/CACHE-SYSTEM.md)**

**Queries must use the fluent helpers** in `Application/Common/Extensions/QueryableExtensions.cs` —
never raw `if` blocks or inline `.Where()` for optional filters. `.WhereIf(...)` skips null/whitespace
strings, null structs, and `false` bools. **A list is sorted only by columns it declares**: the client's
`OrderBy` text never reaches Dynamic LINQ as it came — a query that takes one overrides
`QueryParamsBase.SortableBy` with its `SortColumns` (client name → path), `SortValidationBehaviour` answers
anything else with a 400, and a column a role may not read is not offered to that role (an order ranks what
the payload withheld). `.OrderBy(request.OrderBy ?? "created desc", Sorts)` then ends the sort with the
row's `Id`, so a page is a page of a total order — name the unique column for a projection without one
(`OrderBy(sort, Sorts, nameof(Dto.ProductId))`), and end a sort written in LINQ with its own
`ThenBy(x => x.Id)`. Terminate paging with `ProjectToPagedAsync<TDto>(request)` (Mapster projection, the
usual choice) or `PageByAsync(request)` after a manual `.Select()` — never a bare `.ToListAsync()`.
Soft-delete overrides: `.WithDeleted()`, `.OnlyDeleted()` (recycle bin), `.OnlyActive()`.

**Search boxes** — the single box in a list's filter bar (`app-filter-panel`) is one term matched
against several columns: a name, a phone, a code. Before a list moves onto it, its query must be
answerable from an index. `LIKE '%term%'` cannot use one and scans the tenant's rows on every debounced
keystroke; match a prefix (`LIKE 'term%'`, an indexed column per field) or put a full-text index on the
columns, and read the query plan. Fold the term the way the column is collated — a Turkish name typed
with or without its marks must find the same row. The ikas list is the one exception: ikas runs
that search on its own side (`docs/marketplace/IKAS-INTEGRATION.md`).

---

## Infrastructure

Configurations are `IEntityTypeConfiguration<T>` in `Infrastructure/Data/Configurations/`.
Interceptors already handle audit stamps, soft-delete cascades, and `TenantId` assignment.

> **Soft-delete and tenant filters are global.** Never hand-write `WHERE IsDeleted = 0` or
> `WHERE TenantId = X` — you'll double-filter.

**Background services:** `BackgroundService` + `IServiceScopeFactory` per sweep (a DbContext can't be
injected into a singleton). Sweeps run with **no tenant context**, so call `.IgnoreQueryFilters()` or
they return nothing. Wrap each sweep in try/catch + `ILogger`. Reference: `BusinessMetricsService`,
`QrScanAutoCancelService`.

**Hangfire jobs are enqueued and registered by their concrete type, never an interface.** Hangfire reads
`[AutomaticRetry]`, `[DisableConcurrentExecution]` and the rest off the type it was handed: on an interface
they silently do nothing (a render retried ten times, a sweep run twice). Recurring jobs are registered by
`RecurringJobsKeeper`, again every few minutes.

Configuration lives in `src/backend/Api/.env` — see `.claude/CLAUDE.md`.

---

## API

Endpoint groups implement `IEndpointGroup` (`Api/Common/IEndpointGroup.cs`); the class name becomes
the URL prefix (`Products` → `/api/Products`), overridable via `static virtual string? RoutePrefix`
for nested paths. `MapEndpoints()` auto-discovers them. Use **named static methods, not lambdas** —
lambdas produce unusable OpenAPI operation names, which breaks the generated client.

**Every group belongs to a plan module** — `static virtual TenantModules RequiredModule`, default
`Core`, so a new group is gated without anyone remembering to. `MapEndpoints()` adds
`ModuleGateEndpointFilter` to each group whose module is not `None`: a tenant request whose plan lacks
the module gets a 403 before any handler runs (a request with no `TenantId` — SuperAdmin — passes, and so
does any `.AllowAnonymous()` endpoint, which answers a stranger and so cannot refuse a signed-in one). The
filter and the profile the menu reads ask one question, `SubscriptionStatusDto.EffectiveModules()` — the
plan's modules, and **a VIP's are its plan's too**: VIP lifts what the subscription restricts (the access
level), never what the plan includes — so the screens and the wire cannot disagree. Set
`None` only for the account itself, which every plan keeps (users, notifications, stores, subscription,
platform tooling) and for the invoicing settings, which both modules share; name `Marketplace` for the
online orders. `Stores` is `None` for its reads only (a user cannot be created without choosing a store); its
writes sit in a sub-group behind their own `ModuleGateEndpointFilter(Core)`. A new module needs its
"not enabled" error in `ModuleAccess.NotEnabled` — a test fails until it has one. Never check modules inside
a handler.

**OpenAPI metadata is the handler's XML doc comment** (.NET 10 source generator, `GenerateDocumentationFile`):

- **operationId = method name** — name the handler for the client (`GetExchangeRateStatus`, not `GetStatus`).
- `/// <summary>` → summary (keep it on one line) · `/// <remarks>` → description · `/// <returns>` → the 200's
  description. A handler's `<remarks>` is published, so rationale goes in `//` inside the body.
- **Handlers are `internal static`.** The generator skips private members without a word; the `Map*` overloads
  in `EndpointRouteBuilderExtensions` refuse a private one at startup.
- Never `[EndpointSummary]` / `[EndpointDescription]` / `.WithSummary()` / `.WithDescription()` / `.WithName()` —
  the XML comment overwrites the first four silently, and the name comes from the method.
- On a request/response type only `<summary>` reaches the schema; developer notes go in `<remarks>`.
- The generator publishes the comment's raw XML, so keep `&`, `<`, `>` out of published text (`&amp;` ships literally).
- **A query value with a shape of its own is an `IParsable<T>`** (`DayRange`: `?Periods=2026-09-29/2026-10-01`)
  — minimal APIs bind arrays of them straight off the query string. The generator would draw it as an object
  from its properties, so `OpenApiExtensions.DescribeParsableAsText` publishes it as a string, and the client
  sends text.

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

**Rate limiting** (`RateLimitingExtensions`) — a global budget of 300 req/min covers every endpoint,
partitioned by `user:{id}` when authenticated, `ip:{network}` otherwise. Named policies chain on top via
`.RequireRateLimiting(RateLimitPolicies.X)`; both must admit the request. Add one to any endpoint that is
anonymous, credential-handling, email-sending, or credit-costing; plain authenticated CRUD needs nothing
beyond the baseline. The one exception is an anonymous endpoint that holds nothing and answers only to
an unguessable secret — the TV's pairing poll (`screen/pairing/complete`, 32 random bytes): a budget there
guards nothing, and one tight enough to matter would trip on a shop pairing ten TVs behind one address.

| `RateLimitPolicies.` | Default    | Partition                 | Guards against                    |
| -------------------- | ---------- | ------------------------- | --------------------------------- |
| `Login`              | 10 / min   | client IP                 | brute force / credential stuffing |
| `Register`           | 5 / hour   | client IP                 | tenant farming for welcome credit |
| `PublicScan`         | 30 / min   | client IP                 | catalog enumeration / scraping    |
| ↳ `StaffScan` budget | 120 / min  | **user**, own-shop reads  | a shop's tills sharing the thirty |
| `PublicImage`        | 240 / min  | client IP                 | same, sized for an RFID sweep     |
| `AiGeneration`       | 15 / min   | **tenant**, admitted roles only | bursting the GPU render queue     |
| `SensitiveEmail`     | 5 / 15 min | client IP, **path-aware** | inbox-bombing via password reset  |
| `PriceScreenCode`    | 10 / min   | client IP                 | a TV's code holding server memory |
| `PriceScreenClaim`   | 10 / min   | **user** (IP fallback)    | guessing another shop's TV code   |
| `IntegrationCredentials` | 5 / 10 min | **tenant**, admitted roles only | guessing a third party's credentials through us — each save is a live call to it |

- **`PublicScan` carries two budgets** (`ScanBucket`). A signed-in caller reading its own shop's pieces —
  `codeType` absent or `OwnTenant` — is counted per user on `StaffScan`: a whole shop sits behind one address,
  and the till reads every barcode through this endpoint. Everything else stays on the per-network thirty:
  an anonymous caller, and any request that asks for another tenant's catalogue, signed in or not.
- **A budget the whole shop shares is spent only by a role the endpoint admits** (`ShopBucket`, reading the
  role lists `SecurityExtensions` builds its policies from). The limiter runs before authorization —
  Microsoft's order, so a flood is shed before any work — and a bucket keyed by the tenant alone could be
  drained by a StoreStaff whose calls authorization is about to refuse, locking the owner out. Anyone else
  takes no permit there; authorization refuses them a step later and the global budget counts them.
- **Budgets are configuration**, not code: `RateLimitingOptions` binds the `RateLimiting` section
  (`{ "PermitLimit", "Window" }` per budget), validated at startup and read once — a change needs a restart.
  A new policy means a constant in `RateLimitPolicies`, a `[ValidateObjectMembers]` budget in
  `RateLimitingOptions`, and a line in `appsettings.json`.
- **Every limiter is a token bucket** refilling one permit per `Window / PermitLimit`, so every 429 carries a
  `Retry-After` of one refill interval. Don't swap one for a sliding window (it never sets `RetryAfter`) or a
  fixed window (it reports the whole window, and admits double the budget across a window edge).
- `SensitiveEmail` rides the whole Identity group (`MapIdentityApi` is one builder) but throttles only the
  email-sending paths — everything else gets a no-op limiter, so a shared office IP can't lock users out of
  account management.
- **"Client IP" is `ClientAddressExtensions`** on `HttpContext`: limiters key on `GetClientNetwork()` — an IPv4
  address, or an IPv6 **/64**, since one subscriber holds a whole /64 — and logs name `GetClientIp()`. Never read
  `RemoteIpAddress` directly.
- Rejections return 429 with a localized `ProblemDetails`, and the completion log is raised to **Warning**.
  `ClientIp` goes on a **refused (4xx)** request's completion log only — never a success, so a customer opening a
  QR page leaves no address in Grafana. `UseIdentityEnrichment()` sits between authentication and the rate limiter
  so a rejected signed-in request still carries `UserId` / `TenantId`.

> **`[FromForm]` endpoints must always call `.DisableAntiforgery()`** — otherwise the app throws at
> startup, since KuyumSmart deliberately omits `UseAntiforgery()` (CSRF is handled by `SameSite=Lax`
> cookies). Rationale: `docs/auth/COOKIE-AUTH-MIGRATION.md`.

Angular builds to `src/backend/Api/wwwroot`, served via StaticFiles with `index.html` fallback.

---

## Security

ASP.NET Core Identity, cookie-based (`.KuyumSmart.Auth`, 7-day sliding). SecurityStamp is revalidated
every 3 min so password/role changes propagate fast. Cookies: dev `SameSite=None; Secure`, prod
`SameSite=Lax`; the frontend sends `withCredentials: true`. SuperAdmin impersonation rides a runtime
claim that survives SecurityStamp revalidation.
→ **[docs/auth/COOKIE-AUTH-MIGRATION.md](../../docs/auth/COOKIE-AUTH-MIGRATION.md)**, **[docs/auth/IMPERSONATION.md](../../docs/auth/IMPERSONATION.md)**

## Subscriptions & module gating

Each tenant has one `Subscription` bound to a DB-driven `SubscriptionPlan` (`TenantModules` flags —
`Core`, the counter, and `Marketplace`, the online orders; a plan is one or both — and no price: what a
shop pays is said as each period is opened, `RecordPaymentCommand.Amount`). Use
`ISubscriptionLimitService` for numeric limits; modules are gated per endpoint group
(`IEndpointGroup.RequiredModule`, see **API**), never inside a handler. Status (`Active`/`Overdue`/`Suspended`/`Inactive`) is
**computed at runtime, never stored**, enforced by `SubscriptionStatusMiddleware`.
→ **[docs/SUBSCRIPTION-BILLING-SYSTEM.md](../../docs/SUBSCRIPTION-BILLING-SYSTEM.md)**

---

## Conventions

- **Entities** PascalCase singular (`Product`); **DTOs** suffixed by purpose (`ProductDto`, `CreateProductRequest`).
- **Decimal precision:** `HasPrecision(18, 2)` for money, `(9, 2)` for weighed grams — a jeweler's
  scale reads 2 decimals, **never 3**. A sale line's `UnitPrice` and every rate are `(18, 4)`: a unit
  price can be a kur, and a lira on a dollar fiş is $0,0243. Computed fine-metal grams are the one carve-out: a product of
  weight and fineness, not something anyone weighed, stored `(12, 3)` (`SaleDocument.PureGoldOut` is
  the reference). That is how a has figure is *held*; every screen *prints* it at two decimals, like
  any gram (`formatGrams`, `gram` pipe), so a printed column can sit 0,01 off its printed total. **Strings:** init `= string.Empty;` or configure in EF.
- **Indexes:** never add a standalone `HasIndex(e => e.TenantId)` — `ApplicationDbContext` creates it
  already. Do add explicit unique/composite indexes, e.g. `HasIndex(...).HasFilter("[Status] = 1").IsUnique()`.
- **Enum default:** with `HasDefaultValue(MyEnum.NonZero)`, also call `.HasSentinel(MyEnum.NonZero)`
  or EF emits a sentinel warning.
