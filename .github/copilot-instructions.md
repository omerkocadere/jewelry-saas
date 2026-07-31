# KuyumSmart — AI Coding Agent Instructions

**Multi-tenant SaaS** jewelry store management: stores upload product images,
generate AI-enhanced visuals, create marketing content, and publish to social
media. B2B — multiple stores share one instance with strict tenant isolation.

**Stack:** .NET 10 (Minimal API, EF Core, MediatR, Mapster) + Angular 22
(standalone, PrimeNG, Tailwind v4) + NSwag.

---

## Superpowers Skills — MANDATORY

**You MUST invoke the `using-superpowers` skill at the very start of every conversation, before anything else.**

If there is even a 1% chance a skill applies to what you are doing, you MUST invoke it via the `skill` tool. This is not optional. Do not rationalize skipping it.

Invoke skills **before** any response, exploration, clarification, or code change. Skills tell you HOW to approach the task — read them before you act.

> [!CAUTION]
> **NEVER commit automatically.** Do not run `git commit` or any git write command unless the user explicitly asks.

---

## Agent Rules

**Before touching anything, use the relevant MCP servers — your training data is stale:**

- **Always:** #context7 and #microsoft-docs
- **Frontend involved:** #primeng and #angular-cli as well

Never assume you know the answer — frameworks change and your knowledge is likely out of date even for familiar tech.

- Use the latest .NET 10 / C# 14 / Angular 22 features — no deprecated constructs or legacy patterns.
- Cover error handling, edge cases, race conditions, and security — but only realistic, high-impact concerns, not theoretical ones.
- Apply SOLID, KISS, DRY **pragmatically** — when a principle fights simplicity, explain the trade-off.
- Improve beneficial things you encounter in existing code, even pre-existing — pragmatic, not dogmatic.
- Don't blindly agree — some proposals are wrong. For major decisions, weigh pros/cons and suggest alternatives.
- Never say "this should work" or "you may need to adjust" — verify it.
- Keep business logic out of controllers and UI components. Composition over inheritance. Avoid premature abstraction.
- Don't finish until backend and frontend compile with zero errors and no new lint warnings.

**AI tooling (installed, global):** MCP servers context7, microsoft-docs, primeng, angular-cli. Angular Agent Skills in `.claude/skills/`: `angular-developer` and `angular-new-app`.

**Angular official AI coding guidelines** loaded via `.claude/rules/angular-guidelines.md` (source: https://angular.dev/assets/context/guidelines.md)

---

## Architecture

```
Domain/         → Entities, Result types, base classes (no dependencies)
Application/    → CQRS handlers (MediatR), DTOs, interfaces, pipeline behaviors
Infrastructure/ → EF Core, authentication, caching, external services
Api/            → Minimal API endpoints, extensions, global exception handling
```

Dependencies flow inward: Api → Application → Domain. Infrastructure implements Application interfaces.

---

## New Feature Checklist

Ordered — don't skip or reorder.

1. `Domain/{Entity}/` — Entity (inherit correct base), Enums, `{Entity}Errors.cs`
2. `Infrastructure/Data/Configurations/{Entity}Configuration.cs` — `IEntityTypeConfiguration<T>`
3. `IApplicationDbContext.cs` — add `DbSet<{Entity}>`
4. Add migration (command → see **Migrations** section below)
5. `Application/{Entity}/{Operation}/` — Command/Query + Handler (same file), Validator (separate file)
6. `Application/Common/CacheTags.cs` — add tag constant if the query is cacheable
7. `Api/Endpoints/{Entity}.cs` — endpoint group with correct auth policy
8. **Localization — all 6 files:** `AppTranslations.{tr|en|de}.json` (backend) + `i18n/{tr-TR|en-US|de-DE}.json` (frontend)
9. Regenerate NSwag client (→ see **API Client Regeneration** section below)
10. `src/angular/src/app/features/{feature}/` — component + template + route

---

## Domain Layer

**Entity hierarchy:**

```csharp
BaseEntity<T>              → Id only
BaseAuditableEntity<T>     → + Created, CreatedBy, LastModified, LastModifiedBy
FullAuditableEntity<T>     → + IsDeleted, DeletedAt, DeletedBy (soft delete)
```

**Key interfaces:** `ITenantEntity` (direct `TenantId` field, denormalized) · `ISoftDeletable` · `IMayBelongToTenant` (optional tenant relationship).

**TenantSettings** is a dedicated 1:1 table with `Tenant`. **Never add settings columns to `Tenant` itself** — all tenant preferences go in `TenantSettings`.

**Roles** — defined in `Domain/Common/Roles.cs`, mirrored in `src/angular/src/app/core/constants/app-roles.ts` (keep in sync):

| Role          | Scope        | Notes                                              |
| ------------- | ------------ | -------------------------------------------------- |
| `SuperAdmin`  | Cross-tenant | Bypasses tenant filter, can impersonate any tenant |
| `TenantAdmin` | Own tenant   | Full access within tenant                          |

### Result Pattern & Errors

Never throw for business logic — use `Result` / `Result<T>`. API conversion: `return result.Match(Results.Ok, CustomResults.Problem);`

Never create errors inline. Define as `static readonly` (or factory method for dynamic values) in `{Entity}Errors.cs`, named `{Entity}.{Feature}.{ErrorType}`. **`DeveloperMessage` is always English** — it's the `ILocalizer` fallback; user-facing localized strings live in `AppTranslations.*.json` keyed by `Error.Code`. Positional args (`{0}`) are substituted by `ILocalizer`.

```csharp
public static readonly Error CreateStoreNotFound = Error.NotFound("Product.Create.StoreNotFound", "Store not found.");
public static Error NotFound(int id) => Error.NotFound("Product.Get.NotFound", "Product with ID {0} was not found.", id);
```

Pick the factory matching the HTTP semantic:

| Method                  | HTTP | When                            |
| ----------------------- | ---- | ------------------------------- |
| `Error.Validation`      | 400  | Invalid input                   |
| `Error.NotFound`        | 404  | Entity doesn't exist            |
| `Error.Conflict`        | 409  | Duplicate, constraint violation |
| `Error.Unauthorized`    | 401  | Not authenticated               |
| `Error.Forbidden`       | 403  | Authenticated but not allowed   |
| `Error.Problem`         | 400  | Business rule violation         |
| `Error.Failure`         | 500  | Unexpected failure              |
| `Error.ServiceUnavailable` | 503 | External service down          |

---

## Application Layer

### MediatR Pipeline (order, in `Application/DependencyInjection.cs`)

1. **Logging** → request/response
2. **Validation** → FluentValidation, returns ValidationError
3. **TenantValidation** → blocks non-SuperAdmin without TenantId before cache/handler
4. **Performance** → warns if >500ms
5. **Caching** → `ICacheableQuery`; skips SuperAdmin (no TenantId to prefix the key)
6. **CacheInvalidation** → tag-based invalidation after command success

### CQRS

Use custom interfaces from `Application/Common/Interfaces/Messaging/`, **not** raw MediatR (`IRequest`). Command/Query + Handler go in the **same file**; Validator in a **separate** `{Command}Validator.cs`.

| Interface (+ matching Handler)   | Returns             |
| -------------------------------- | ------------------- |
| `IQuery<TResponse>`              | `Result<TResponse>` |
| `ICommand`                       | `Result`            |
| `ICommand<TResponse>`            | `Result<TResponse>` |

```csharp
public record CreateTenantCommand(string Name) : ICommand<int>;
public class CreateTenantCommandHandler(IApplicationDbContext db) : ICommandHandler<CreateTenantCommand, int> { }
```

**`ITenantScoped`** — apply to the **command/query only**, never the handler. Behaviors check the request type at runtime; the handler marker has no effect.

```csharp
public sealed record CreateProductCommand : ICommand<int>, ITenantScoped, ICacheInvalidating { ... }
```

**Validators** can inject services (FluentValidation DI). Use `localizer["Code"]` for `WithName`/`WithMessage`, `localizer.Format("Key", args)` for parameterized messages.

### Caching

- `ICacheableQuery` (`CacheKey`, `Expiration`, `Tags`) · `ICacheInvalidating` (tags to invalidate) · default TTL 30 min (L2).
- `ITenantScoped` queries get auto-prefixed keys `t:{tenantId}:{key}`.
- **Always use constants from `Application/Common/CacheTags.cs`** — never inline tag strings; add the constant first for a new cacheable aggregate.
- Mapster for entity → DTO mapping.

> Full cache architecture, tag registry, invalidation, known gaps → **[docs/CACHE-SYSTEM.md](../docs/CACHE-SYSTEM.md)**.

### QueryableExtensions

Query handlers **must** use the fluent helpers in `Application/Common/Extensions/QueryableExtensions.cs` — never raw `if` blocks or inline `.Where()` for optional filters.

```csharp
.WhereIf(request.SearchTerm, p => p.Name.Contains(request.SearchTerm!))   // string?: skips if null/whitespace
.WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value) // struct?: skips if null
.WhereIf(request.IsActive.HasValue, p => p.IsActive == request.IsActive!.Value) // bool: skips if false
.OrderBy(request.OrderBy ?? "Name asc").ThenBy("CreatedAt desc")          // dynamic sort from frontend string
```

Terminate paginated queries with `ProjectToPagedAsync<TDto>(request)` (with projection via Mapster, most common) or `PageByAsync(request)` (after manual `.Select()` to DTO) — never manual `.ToListAsync()`. Soft-delete overrides: `.WithDeleted()`, `.OnlyDeleted()` (recycle bin), `.OnlyActive()`.

---

## Infrastructure Layer

### EF Core

- Configurations: `IEntityTypeConfiguration<T>` in `Infrastructure/Data/Configurations/`.
- Interceptors auto-handle audit timestamps, soft-delete cascades, and `TenantId` assignment on `ITenantEntity`.
- Soft-delete and tenant filters are **global** — never manually add `WHERE IsDeleted = 0` or `WHERE TenantId = X`.

### Migrations

Run from **repo root**:

```bash
dotnet ef migrations add {Name} --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
dotnet ef migrations remove --project src/backend/Infrastructure --startup-project src/backend/Api
dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
```

Secrets live in **`src/backend/Api/.env`** (loaded by DotNetEnv at startup, git-ignored) — look there for the keys. Nested config keys use `__`, e.g. `ConnectionStrings__ProdConnection`, `SuperAdmin__Email`, `SuperAdmin__Password`, `AWS__CloudFront__PrivateKeyPem`, `AiStudio__FalAi__ApiKey`. Add or edit secrets in that file; real OS/CI environment variables override it (`NoClobber`).

### Background Services

`BackgroundService` + `IServiceScopeFactory` per sweep (DbContext can't be injected into singletons). Call `.IgnoreQueryFilters()` — sweeps have no tenant context. Wrap each sweep in try/catch + `ILogger`. Register with `AddHostedService<...>()`. Reference: `BusinessMetricsService`, `QrScanAutoCancelService`.

---

## API Layer

Endpoint groups inherit `EndpointGroupBase` in `Api/Endpoints/`; class name → URL prefix (`Products` → `api/products`, override `GroupName` to differ). Implement `Map(RouteGroupBuilder)`. Use **named static methods, not lambdas** (required for OpenAPI operation names). `MapEndpoints()` auto-discovers all groups.

```csharp
public class Products : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder group) => group.MapGet(GetProduct, "{id}");
    static async Task<IResult> GetProduct(int id, IMediator mediator) =>
        (await mediator.Send(new GetProductQuery(id))).Match(Results.Ok, CustomResults.Problem);
}
```

**Authorization** — use named constants, never inline role strings:

| Policy                                             | Allowed                       | Use for                  |
| -------------------------------------------------- | ----------------------------- | ------------------------ |
| `.RequireAuthorization()`                          | Any authenticated user        | Read-only, all roles     |
| `SecurityExtensions.TenantAdminPolicy`             | `TenantAdmin`                 | Tenant write operations  |
| `SecurityExtensions.TenantAdminOrSuperAdminPolicy` | `TenantAdmin` or `SuperAdmin` | Trash, restore, bulk ops |
| `SecurityExtensions.SuperAdminPolicy`              | `SuperAdmin`                  | Platform admin ops       |
| `.AllowAnonymous()`                                | Anyone                        | Public endpoints (scan)  |

> **`[FromForm]` endpoints must always call `.DisableAntiforgery()`.** .NET 8+ marks them as requiring antiforgery; without it the app throws at startup since KuyumSmart deliberately omits `UseAntiforgery()` (CSRF handled by `SameSite=Lax` cookies). Revisit if `UseAntiforgery()` is ever added. Rationale: `docs/COOKIE-AUTH-MIGRATION.md`.

SPA hosting: Angular builds to `src/backend/Api/wwwroot`, served via StaticFiles with `index.html` fallback.

---

## Subscription System

Each tenant has one `Subscription` bound to a DB-driven `SubscriptionPlan` (per-seat pricing, `TenantModules` flag-based gating). Use `ISubscriptionLimitService` for numeric limits, `subscription.GetEffectiveModules()` for module gating. Status (`Active`/`Overdue`/`Suspended`/`Inactive`) is computed at runtime — never stored — and enforced by `SubscriptionStatusMiddleware`.

> Full reference → **[docs/SUBSCRIPTION-BILLING-SYSTEM.md](../docs/SUBSCRIPTION-BILLING-SYSTEM.md)**.

---

## Frontend (Angular 22)

**Angular general rules:** call #angular-cli MCP `get_best_practices` (live, version-specific — the official Angular guideline) before writing frontend code; the `angular-developer` skill covers idiomatic patterns too.

**Modernize on touch (v22):** the codebase was scaffolded on Angular 21 — when you edit an existing Angular file, modernize it with the official automated migration schematics rather than manual rewrites: `ng generate @angular/core:{control-flow|signal-input-migration|signal-queries-migration|output-migration|inject|self-closing-tag}`, scoped via `--path`. The `angular-developer` skill (`references/migrations.md`) is the authoritative list and tracks the installed version. Keep it scoped to the file you touch — don't sweep unrelated files. (App is already zoneless — no OnPush/zoneless migration needed.)

**Structure:** `core/` (singletons: auth, state, interceptors, i18n, layout; `core/api/` = NSwag client) · `features/` (lazy-loaded) · `shared/` (reusable). Path aliases: `@core/*`, `@features/*`, `@shared/*`.

### TableState (lazy p-table)

Every `p-table` with `[lazy]="true"` **must** use `TableState<TDto>` from `@core/ui` (provide it in the component). Never manage pagination/sorting/filter-debouncing manually.

```typescript
readonly productsTable = inject(TableState<ProductDto>);
ngOnInit() {
  this.productsTable.withFilter(this.filterForm)             // omit withFilter for filter-less tables
    .connectSource((f, args) => this.api.getProducts(f.categoryId, ...args));
}
```

`args` is `[pageNumber, pageSize, orderBy, searchTerm]` — spread last to match NSwag signatures. Full guide: `src/angular/src/app/core/ui/TABLE-STATE-USAGE.md`.

### CoreContext & Helpers

Inject `CoreContext` instead of PrimeNG services directly: `core.session`, `core.busy`, `core.msg` (toast — **not** `toast`), `core.error`, `core.confirm`, `core.can('perm')`, `core.canAny(...)`. Underlying helpers (`ToastHelper`, `ConfirmDialogHelper`, `GlobalDialogHelper`) handle ExpressionChanged errors, type-to-confirm, and global modals.

### i18n (Transloco)

`@jsverse/transloco`; languages `en-US` (default), `tr-TR`, `de-DE`; files `src/angular/public/assets/i18n/{lang}.json`. Use `injectT()`: `t('products.title')` in template, `this.t('key', { count: 5 })` in TS.

### Styling

> **Always consult `docs/DESIGN-SYSTEM.md`** before writing UI — colors, components, and the **error/empty state standards (Section 17)** every page must follow. Never invent ad-hoc error/empty designs.

PrimeNG for interactive components, Tailwind v4 for layout/spacing/color.

### API & Errors

NSwag methods return RxJS Observables. Data loading → `rxResource` / `toSignal()`; local state → `signal`; derived → `computed`; synced dependent → `linkedSignal`; mutations & navigation → `subscribe`. Backend failures surface as `ApiException`; read the code via `error.result.errors[0].code`. Set the `SUPPRESS_ERROR_TOAST` `HttpContext` token to suppress the global error interceptor's auto-toast when handling inline.

---

## Security

- Defense in depth, least privilege, validate **all** inputs on both ends (backend FluentValidation is authoritative — never trust the frontend alone).
- Never trust a client-provided tenant ID — always use `ICurrentUser.TenantId` from auth claims. It is **null for SuperAdmin** — null-check before use (`TenantId!.Value` only when `ITenantScoped` guarantees it).
- Audit logs must include tenant context.

**Auth:** ASP.NET Core Identity, cookie-based (`.KuyumSmart.Auth`, 7-day sliding). SecurityStamp revalidated every 5 min (password/role changes propagate fast). Cookies: dev `SameSite=None; Secure`, prod `SameSite=Lax`; frontend sends `withCredentials: true`. SuperAdmin impersonation via runtime claim, preserved across SecurityStamp revalidation. Detail: `docs/COOKIE-AUTH-MIGRATION.md`, `docs/IMPERSONATION.md`.

---

## Conventions

- **Entities** PascalCase singular (`Product`); **DTOs** suffixed by purpose (`ProductDto`, `CreateProductRequest`).
- **Decimal precision:** `HasPrecision(18, 2)` prices, `(9, 3)` weights. **Strings:** init `= string.Empty;` or configure in EF.
- **Indexes:** don't add a standalone `HasIndex(e => e.TenantId)` for tenant entities — `ApplicationDbContext` auto-creates it. Do add explicit unique/composite indexes for uniqueness or query shape, e.g. filtered unique `HasIndex(...).HasFilter("[Status] = 1").IsUnique()`.
- **Enum default:** with `HasDefaultValue(MyEnum.NonZero)`, also call `.HasSentinel(MyEnum.NonZero)` or EF emits a sentinel warning.
- **Comments:** Write comments liberally. Explain the WHY behind logic, domain rules, non-obvious decisions, and anything a reader might pause on. Default to commenting — silence is not preferred here.

---

## Build & Run

```powershell
.\StartKuyumSmart.ps1             # Full stack (Angular + .NET + Cloudflare Tunnel)
cd src/backend/Api && dotnet run  # http://localhost:5122
cd src/angular && npm start       # http://localhost:4201
```

### API Client Regeneration

`api-client.ts` is the NSwag-generated client from the backend OpenAPI spec — the source of truth. **Never edit it manually.** Regenerate after backend changes — **the coding agent does this autonomously, never asks the user to do it.** Two background terminals are needed (`npm run nswag` in the same terminal as `dotnet run` kills the backend):

```powershell
# Terminal 1 — run in background, wait for "Now listening on: http://localhost:5122"
cd src/backend/Api && dotnet run

# Terminal 2 — run after backend is ready
cd src/angular && npm run nswag
```

---

## Documentation Reference

Deep-dive docs in `docs/` — prefer linking over duplicating.

| Doc                                                                            | Covers                                                                                                            |
| ------------------------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------- |
| [PROJECT-PLAN-REFERENCE.md](../docs/PROJECT-PLAN-REFERENCE.md)                 | Full system reference: entities, endpoints, pricing, image management, label generation, lifecycle, public access |
| [AI-STUDIO-SYSTEM.md](../docs/AI-STUDIO-SYSTEM.md)                             | AI Studio canonical reference: credit wallet, render pipeline, scene catalog/channels/composer, library/export, fal.ai provider, out-of-scope decisions, commercial model rationale & AI+ vision |
| [CACHE-SYSTEM.md](../docs/CACHE-SYSTEM.md)                                     | Cache architecture, tag registry, invalidation patterns, known gaps                                               |
| [DESIGN-SYSTEM.md](../docs/DESIGN-SYSTEM.md)                                   | UI tokens, component patterns, error/empty state standards                                                        |
| [SUBSCRIPTION-BILLING-SYSTEM.md](../docs/SUBSCRIPTION-BILLING-SYSTEM.md)       | Plans, access levels, billing lifecycle                                                                           |
| [COOKIE-AUTH-MIGRATION.md](../docs/COOKIE-AUTH-MIGRATION.md)                   | Cookie auth architecture, SameSite behavior, CSRF rationale, identity endpoint flow, logout mechanism             |
| [CROSS-TAB-AUTH-SYNC.md](../docs/CROSS-TAB-AUTH-SYNC.md)                       | Cross-tab auth state sync via `BroadcastChannel` (login/logout/impersonation propagation)                         |
| [INVENTORY-SCAN.md](../docs/INVENTORY-SCAN.md)                                 | RFID + QR inventory scan workflows, API endpoints, snapshot logic, StateChanged handling                          |
| [IMPERSONATION.md](../docs/IMPERSONATION.md)                                   | SuperAdmin impersonation flow and session semantics                                                               |
| [CONCURRENT-SESSION-LIMIT.md](../docs/CONCURRENT-SESSION-LIMIT.md)             | Single active session per user (last-login-wins)                                                                  |
| [EF-GLOBAL-QUERY-FILTER-WARNING.md](../docs/EF-GLOBAL-QUERY-FILTER-WARNING.md) | EF Core global query filter + required navigation warning and mitigation                                          |
| [I18N-GUIDE.md](../docs/I18N-GUIDE.md)                                         | Transloco setup, pluralization, lazy loading                                                                      |
| [IMAGE-MANAGEMENT.md](../docs/IMAGE-MANAGEMENT.md)                             | Image pipeline, frontend compression, size variants, CloudFront CDN, S3 keys, orphan tracking                    |
| [ZPL.md](../docs/ZPL.md)                                                       | Zebra ZD621R RFID label printing: ZPL templates, hardware integration                                             |
| [SSE-SCALING.md](../docs/SSE-SCALING.md)                                       | SSE real-time push architecture, multi-instance scaling strategies (sticky sessions vs Redis Pub/Sub)             |
| [TRANSFER-REQUESTS.md](../docs/TRANSFER-REQUESTS.md)                           | Inter-store transfer workflow: entities, approval flow, SSE notifications, auth model, DTOs, cache strategy       |
| [AI-JEWELRY-IMAGE-PLAYBOOK.md](../docs/AI-JEWELRY-IMAGE-PLAYBOOK.md)           | Reference/standard for AI jewelry image generation — evidence base, vendor prompt recipe, creative standard, model table |
| [PRICING-MODES.md](../docs/PRICING-MODES.md)                                   | GramBased & FixedCost pricing modes, karat-to-fineness constants, mode-transition rules, confidential field access |
| [NSWAG-CLIENT.md](../docs/NSWAG-CLIENT.md)                                     | NSwag TypeScript client generation: tag → client mapping, config reference, date/nullable handling                |
| [PWA-SETUP.md](../docs/PWA-SETUP.md)                                           | Manifest-only PWA setup, icon set, why no Service Worker                                                          |
| [KUYUMSMART-CONTEXT.md](../docs/KUYUMSMART-CONTEXT.md)                         | Product/marketing context for content generation: what KuyumSmart is, audience, brand tone, feature→benefit map   |

---

**Target:** .NET 10 / C# 14 / Angular 22 | **Updated:** June 2026 (rev 9 — Angular 22 + modernize-on-touch)
