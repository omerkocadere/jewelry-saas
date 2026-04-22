# KuyumSmart — AI Coding Agent Instructions

## Project Overview

**Multi-tenant SaaS** jewelry store management system enabling jewelry stores to:

- Upload product images and generate AI-enhanced visuals (background replacement, alternate angles)
- Create marketing content and publish to social media (Facebook, Instagram, X)

**Tech Stack:** .NET 10 (Minimal API, EF Core, MediatR, Mapster) + Angular 21 (standalone, PrimeNG, Tailwind v4) + NSwag

**B2B Model:** Multiple stores share the same instance with strict data isolation.

---

## Agent Rules

Before touching anything, ALWAYS use the relevant MCP servers — your training data is stale:

- **Always:** #context7 and #microsoft-learn
- **If frontend is involved:** #primeng as well

Do this every time you are working with a language, framework, library etc. Never assume that you know the answer as these things change frequently. Your training date is in the past so your knowledge is likely out of date, even if it is a technology you are familiar with.

Make sure you use latest .NET 10 / C# 14 / Angular v21 syntax and best practices (flag anything that could be written with newer language features). No deprecated or legacy patterns.

Do not blindly agree with user proposals — some may be incorrect. For every major decision, discuss pros/cons, explain the chosen approach, and suggest alternatives.

Never say "this should work" or "you may need to adjust" — verify it works.

---

## Code Quality

Apply SOLID, KISS, DRY **pragmatically** — if a principle conflicts with simplicity, explain the trade-off. Keep business logic out of controllers and UI components. Prefer composition over inheritance. Avoid premature abstraction.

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

Use this for every new entity/feature. Steps are in order — don't skip or reorder.

**Backend:**

1. `Domain/{Entity}/` — Entity class (inherit correct base), Enums, `{Entity}Errors.cs`
2. `Infrastructure/Data/Configurations/{Entity}Configuration.cs` — EF config (`IEntityTypeConfiguration<T>`)
3. `IApplicationDbContext.cs` — Add `DbSet<{Entity}>`
4. Run migration from **repo root**: `dotnet ef migrations add {Name} --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations`
5. `Application/{Entity}/{Operation}/` — Command or Query + Handler (same file), Validator (separate file)
6. `Application/Common/CacheTags.cs` — Add new tag constant if query is cacheable
7. `Api/Endpoints/{Entity}.cs` — Endpoint group with correct auth policy

**Localization (6 files — all must be updated):** 8. `backend/Api/Resources/Localization/AppTranslations.tr.json` 9. `backend/Api/Resources/Localization/AppTranslations.en.json` 10. `backend/Api/Resources/Localization/AppTranslations.de.json` 11. `angular/public/assets/i18n/tr-TR.json` 12. `angular/public/assets/i18n/en-US.json` 13. `angular/public/assets/i18n/de-DE.json`

**Frontend:** 14. Regenerate NSwag client: `dotnet run` (Terminal 1) → `npm run nswag` (Terminal 2) 15. `angular/src/app/features/{feature}/` — Component + template + route

---

## Domain Layer

### Entity Hierarchy

```csharp
BaseEntity<T>              → Id only
BaseAuditableEntity<T>     → + Created, CreatedBy, LastModified, LastModifiedBy
FullAuditableEntity<T>     → + IsDeleted, DeletedAt, DeletedBy (soft delete)
```

### Key Interfaces

- `ITenantEntity` — entities with a direct `TenantId` field (denormalized for query performance)
- `ISoftDeletable` — soft-delete contract (`IsDeleted`, `DeletedAt`, `DeletedBy`)
- `IMayBelongToTenant` — optional tenant relationship

### TenantSettings

`TenantSettings` is a **dedicated table** with a 1:1 relationship to `Tenant` — every tenant has exactly one row. It holds all mutable tenant-level preferences:

| Field                   | Type              | Description                                              |
| ----------------------- | ----------------- | -------------------------------------------------------- |
| `AllowPublicProducts`   | `bool`            | Master switch for public short-code product access       |
| `PreferredCurrency`     | `DisplayCurrency` | Display currency (prices stored in TRY, shown converted) |
| `DefaultLabelType`      | `LabelType?`      | Pre-selected label type for label generation             |
| `DefaultLabelSheetSize` | `LabelSheetSize?` | Pre-selected sheet size for label generation             |

**Do not add settings columns to `Tenant` itself** — all new tenant preferences go in `TenantSettings`. Access via `dbContext.TenantSettings.Where(s => s.TenantId == currentUser.TenantId!.Value)`.

The `/api/settings` endpoint group exposes `GET/PUT label-defaults` and `PUT currency` (all `TenantAdminPolicy`).

### Roles

Defined in `Domain/Common/Roles.cs`, mirrored in `angular/src/app/core/constants/app-roles.ts`. Keep in sync.

| Role          | Scope        | Notes                                              |
| ------------- | ------------ | -------------------------------------------------- |
| `SuperAdmin`  | Cross-tenant | Bypasses tenant filter, can impersonate any tenant |
| `TenantAdmin` | Own tenant   | Full access within tenant                          |
| `TenantStaff` | Own tenant   | Default role for registered users                  |

### Result Pattern

Never throw exceptions for business logic. Use `Result` or `Result<T>`.

### Domain Errors

Never create errors inline. Always define as `static readonly` in `{Entity}Errors.cs`.
Naming: `{Entity}.{Feature}.{ErrorType}` (e.g. `"Product.Create.InvalidPrice"`)

**Domain `DeveloperMessage` must always be in English.** It is the developer-facing fallback used by `ILocalizer` when no `AppTranslations` key is found. User-facing localized messages belong in `AppTranslations.{tr|en|de}.json`, keyed by `Error.Code`. Never put Turkish or other language strings in domain error definitions.

**All Error factory methods** (use the one matching the HTTP semantic):

| Method                                 | HTTP | When                            |
| -------------------------------------- | ---- | ------------------------------- |
| `Error.Validation(code, msg, args?)`   | 400  | Invalid input                   |
| `Error.NotFound(code, msg, args?)`     | 404  | Entity doesn't exist            |
| `Error.Conflict(code, msg, args?)`     | 409  | Duplicate, constraint violation |
| `Error.Unauthorized(code, msg, args?)` | 401  | Not authenticated               |
| `Error.Forbidden(code, msg, args?)`    | 403  | Authenticated but not allowed   |
| `Error.Problem(code, msg, args?)`      | 400  | Business rule violation         |
| `Error.Failure(code, msg, args?)`      | 500  | Unexpected failure              |
| `Error.ServiceUnavailable(code, msg)`  | 503  | External service down           |

Use positional args for dynamic values — they are applied by `ILocalizer` to the localized template:

```csharp
// ✅ Static error
public static readonly Error CreateStoreNotFound = Error.NotFound(
    "Product.Create.StoreNotFound", "Store not found.");

// ✅ Dynamic error with positional args — {0} is substituted in AppTranslations
public static Error NotFound(int id) =>
    Error.NotFound("Product.Get.NotFound", "Product with ID {0} was not found.", id);

// ❌ WRONG — inline creation
return Result.Failure<Product>(Error.NotFound("Product.NotFound", "..."));

// API endpoint conversion
return result.Match(Results.Ok, CustomResults.Problem);
```

---

## Application Layer

### MediatR Pipeline Behaviors

1. UnhandledExceptionBehaviour → Catches/logs exceptions
2. LoggingBehaviour → Logs request/response
3. ValidationBehaviour → FluentValidation, returns ValidationError
4. PerformanceBehaviour → Warns if >500ms
5. CachingBehaviour → Query caching (`ICacheableQuery`)
6. CacheInvalidationBehaviour → Tag-based cache invalidation after command success
7. TenantValidationBehaviour → Validates tenant context on tenant-scoped operations

### CQRS Pattern

Always use custom interfaces from `Application/Common/Interfaces/Messaging/`, NOT raw MediatR interfaces.

- Command/Query + Handler → **same file**
- Validator → **separate file** (`{Command}Validator.cs`)

```csharp
// ✅ Application/Tenants/Create/CreateTenantCommand.cs
public record CreateTenantCommand(string Name) : ICommand<int>;

public class CreateTenantCommandHandler(
    IApplicationDbContext dbContext
) : ICommandHandler<CreateTenantCommand, int> { }

// ✅ Application/Tenants/Create/CreateTenantCommandValidator.cs
public class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

// ❌ WRONG — raw MediatR interfaces
public record GetProductQuery(int Id) : IRequest<Result<ProductDto>>;
```

| Interface                                                      | Returns             |
| -------------------------------------------------------------- | ------------------- |
| `IQuery<TResponse>` / `IQueryHandler<TQuery, TResponse>`       | `Result<TResponse>` |
| `ICommand` / `ICommandHandler<TCommand>`                       | `Result`            |
| `ICommand<TResponse>` / `ICommandHandler<TCommand, TResponse>` | `Result<TResponse>` |

### ITenantScoped

Apply `ITenantScoped` only to the **command or query** — never to the handler. Pipeline behaviors (`TenantValidationBehaviour`, `CachingBehaviour`, `CacheInvalidationBehaviour`) check the request type at runtime; the handler marker has no effect.

```csharp
// ✅ ITenantScoped on command only
public sealed record CreateProductCommand : ICommand<int>, ITenantScoped, ICacheInvalidating { ... }
```

### Validator Dependency Injection

Validators can inject services via constructor (FluentValidation DI):

```csharp
public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
    {
        // Use localizer["PropertyName.Code"] for WithName()
        // Use localizer["ValidationKey"] for WithMessage()
        // Use localizer.Format("Key", args) for parameterized messages
    }
}
```

### Caching

- `ICacheableQuery` — marks queries as cacheable (`CacheKey`, `Expiration`, `Tags`)
- `ICacheInvalidating` — tags to invalidate after successful command
- Tenant-scoped queries (`ITenantScoped`) get automatic prefixed keys: `"t:{tenantId}:{key}"`
- Default TTL: 30 minutes (L2 cache)

**Always use constants from `Application/Common/CacheTags.cs`** — never inline tag strings. When adding a feature with a new cacheable aggregate, add its tag constant there first.

Current registered tags: `all`, `categories`, `dashboard`, `label-defaults`, `stores`, `tenant-category-settings`, `tenant-report`, `tenants`.

> For complete cache architecture, tag registry, invalidation patterns, and known gaps see **[docs/CACHE-SYSTEM.md](../docs/CACHE-SYSTEM.md)**.

Use Mapster for entity-to-DTO mapping.

### QueryableExtensions

All query handlers **must** use the fluent extensions in `Application/Common/Extensions/QueryableExtensions.cs` — never use raw `if` blocks or inline `.Where()` for optional filters.

**WhereIf** — apply a filter only when the value is present:

```csharp
// ✅ string? overload: skips if null/whitespace
.WhereIf(request.SearchTerm, p => p.Name.Contains(request.SearchTerm!))

// ✅ struct? overload: skips if null
.WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)

// ✅ bool overload: skips if false
.WhereIf(request.IsActive.HasValue, p => p.IsActive == request.IsActive!.Value)

// ❌ WRONG — inline if block
if (!string.IsNullOrEmpty(request.SearchTerm))
    query = query.Where(p => p.Name.Contains(request.SearchTerm));
```

**OrderBy / ThenBy** — dynamic sorting from `request.OrderBy` (string from frontend, e.g. `"name asc"`):

```csharp
.OrderBy(request.OrderBy ?? "Name asc")   // falls back to default
.ThenBy("CreatedAt desc")                 // compound sort
```

**Pagination + projection** — always terminate with one of these, never call `.ToListAsync()` manually in paginated queries:

```csharp
// Projects entity → DTO and paginates in one call (most common)
var result = await dbContext.Products
    .WhereIf(...)
    .OrderBy(request.OrderBy ?? "Name")
    .ProjectToPagedAsync<ProductDto>(request);

// Use when no projection is needed (entity returned directly)
var result = await dbContext.Products
    .WhereIf(...)
    .OrderBy(request.OrderBy ?? "Name")
    .PageByAsync(request);
```

**Soft-delete variants** — override the global query filter when needed:

```csharp
.WithDeleted()   // include soft-deleted records
.OnlyDeleted()   // only soft-deleted records (recycle bin)
.OnlyActive()    // explicit active-only (default, use for clarity)
```

### IApplicationDbContext — Available DbSets

`Tenants`, `TenantSettings`, `Products`, `ProductCodeCounters`, `Stores`, `ExchangeRates`, `Categories`, `TenantCategorySettings`, `ProductImages`, `OrphanedS3Images`, `InventoryStocks`, `InventoryStockDetails`, `InventoryStockProductSnapshots`, `Subscriptions`, `SubscriptionPeriods`, `Payments`, `Users` (IQueryable, read-only via Identity).

---

## Infrastructure Layer

### EF Core

- **DbContext:** `ApplicationDbContext` (inherits `IdentityDbContext<ApplicationUser, IdentityRole<int>, int>`)
- **Configurations:** `IEntityTypeConfiguration<T>` in `Data/Configurations/`
- **Interceptors:**
  - `AuditableEntityInterceptor` — sets Created/LastModified timestamps and user IDs
  - `SoftDeleteInterceptor` — converts hard deletes to soft, cascades to related entities
  - `TenantEntityInterceptor` — auto-sets `TenantId` on `ITenantEntity` instances
- **Soft Delete Filter:** Auto-applied to `ISoftDeletable` entities
- **Tenant Query Filter:** Auto-scopes all tenant entities by `ICurrentUser.TenantId`

### Migrations

Run all EF commands from **repo root** (`src/`):

```bash
dotnet ef migrations add {Name} --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations
dotnet ef migrations remove --project backend/Infrastructure --startup-project backend/Api
dotnet ef database update --project backend/Infrastructure --startup-project backend/Api
dotnet ef database drop --project backend/Infrastructure --startup-project backend/Api --force
```

Secrets:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<conn-string>" --project backend/Api/Api.csproj
dotnet user-secrets set "SuperAdmin:Email" "<email>" --project backend/Api/Api.csproj
dotnet user-secrets set "SuperAdmin:Password" "<password>" --project backend/Api/Api.csproj
```

---

## API Layer

### Endpoint Organization

1. Create class inheriting from `EndpointGroupBase` in `Api/Endpoints/`
2. Override `GroupName` property (optional — defaults to class name)
3. Implement `Map(RouteGroupBuilder group)`
4. Use **named static methods**, not lambdas — required for OpenAPI operation names

```csharp
public class Products : EndpointGroupBase
{
    public override string GroupName => "products";

    public override void Map(RouteGroupBuilder group)
    {
        group.MapGet(GetProduct, "{id}");
        group.MapPost(CreateProduct);
    }

    static async Task<IResult> GetProduct(int id, IMediator mediator)
    {
        var result = await mediator.Send(new GetProductQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
```

### Authorization Policies

Use named constants from `SecurityExtensions` — never inline role strings:

| Constant                                           | Allowed Roles                 | Use when                     |
| -------------------------------------------------- | ----------------------------- | ---------------------------- |
| `.RequireAuthorization()`                          | Any authenticated user        | Read-only, all roles         |
| `SecurityExtensions.TenantAdminPolicy`             | `TenantAdmin` only            | Tenant write operations      |
| `SecurityExtensions.TenantAdminOrSuperAdminPolicy` | `TenantAdmin` or `SuperAdmin` | Trash, restore, bulk ops     |
| `SecurityExtensions.SuperAdminPolicy`              | `SuperAdmin` only             | Platform admin ops           |
| `.AllowAnonymous()`                                | Anyone                        | Public endpoints (e.g. scan) |

```csharp
// ✅
groupBuilder.MapPost(CreateProduct).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);
groupBuilder.MapGet(ScanProduct, "scan/{code}").AllowAnonymous();

// ❌ WRONG — inline role string
groupBuilder.MapPost(CreateProduct).RequireAuthorization(p => p.RequireRole("TenantAdmin"));
```

### Endpoint Routing Convention

`EndpointGroupBase` subclass name → URL prefix: class `Products` → `api/products`. Override `GroupName` only if the URL must differ from the class name.

> **`[FromForm]` endpoints** in this project **must always call `.DisableAntiforgery()`**. .NET 8+ automatically marks `[FromForm]` endpoints as requiring antiforgery validation — omitting `.DisableAntiforgery()` causes a startup exception when `UseAntiforgery()` is not in the pipeline. KuyumSmart deliberately does not use `UseAntiforgery()` middleware; CSRF is handled by `SameSite=Lax` cookies in production instead. Full rationale: `docs/COOKIE-AUTH-MIGRATION.md`. If you ever add `UseAntiforgery()` to the pipeline, this rule must be revisited.

### Global Extensions (Program.cs)

- `AddExceptionHandling()` / `UseExceptionHandling()`
- `AddSecurity()` / `UseSecurity()`
- `AddOpenApiWithSecurity()` / `UseOpenApiWithSecurity()`
- `AddCorsPolicy()` / `UseCorsPolicy()`
- `MapEndpoints()` — auto-discovers all `EndpointGroupBase` classes

SPA hosting: Angular builds to `backend/Api/wwwroot`, served via StaticFiles middleware with fallback to `index.html`.

---

## Subscription System

Tenants have a subscription that gates feature access. Inject `ISubscriptionLimitService` in command handlers to enforce limits before writing.

**Plans** (configured in `appsettings.json → Subscription`):

| Plan         | MaxUsers  | MaxProducts | MaxStores |
| ------------ | --------- | ----------- | --------- |
| `Basic`      | 3         | 100         | 1         |
| `Pro`        | 10        | 1,000       | 5         |
| `Enterprise` | unlimited | unlimited   | unlimited |

**AccessLevel** — computed from subscription dates, never stored:

| Level         | Meaning                      | What's allowed       |
| ------------- | ---------------------------- | -------------------- |
| `Full`        | Active subscription          | Everything           |
| `ReadOnly`    | Suspended (overdue >30 days) | Read only, no writes |
| `PaymentOnly` | Inactive                     | Payment page only    |

**Feature gating pattern in command handlers:**

```csharp
var limitCheck = await limitService.CanAddProductAsync(currentUser.TenantId!.Value);
if (!limitCheck.IsAllowed)
    return Result.Failure<int>(SubscriptionErrors.ProductLimitReached(limitCheck.CurrentCount, limitCheck.Limit));
```

The `SubscriptionStatusMiddleware` enforces `ReadOnly`/`PaymentOnly` at the HTTP layer — write endpoints automatically return 403 with `Subscription.Suspended.WriteAttempt` when suspended.

---

## Frontend (Angular 21)

### Project Structure

```
app/
├── core/               → Singletons: auth, state, interceptors, i18n, services, layout
│   ├── api/            → NSwag-generated client (never edit api-client.ts)
│   ├── auth/           → AuthService, guards, impersonation, cross-tab sync
│   ├── components/     → App-wide components (subscription banner/notifications)
│   ├── constants/      → AppRoles, ErrorCodes, LanguageCodes
│   ├── context/        → CoreContext (DI facade for common services)
│   ├── data/           → LookupDataService (categories, stores, tenant settings)
│   ├── i18n/           → Transloco setup, injectT(), language service/interceptor
│   ├── interceptors/   → HTTP interceptors (credentials, loading, error, subscription)
│   ├── layout/         → AppShell, menu configuration
│   ├── services/       → ToastHelper, ConfirmDialogHelper, GlobalDialogHelper, theme, barcode/camera
│   ├── state/          → Signal stores (SessionStore, SubscriptionStore, NavigationStore)
│   ├── ui/             → UI state (BusyStore, ErrorStore, TableState + directive)
│   └── utils/          → Form utilities, modal history, touch ripple
├── features/           → Lazy-loaded feature modules (products, stores, admin, platform, auth)
└── shared/             → Reusable components, pipes, directives, validators, UI primitives
```

### Path Aliases (tsconfig)

```
@core/*      → src/app/core/*
@features/*  → src/app/features/*
@shared/*    → src/app/shared/*
```

### Key Patterns

- **Standalone components** — no NgModules
- **Signal-based reactivity** — `signal()` for state, `computed()` for derived values
- **Functional DI** — prefer `inject()` over constructor injection
- **Template separation** — always use `templateUrl: './component.html'`
- **File naming** — kebab-case `.ts` (not `.component.ts`)

### TableState (lazy p-table)

Every `p-table` with `[lazy]="true"` **must** use `TableState<TDto>` from `@core/ui`. Never manage pagination, sorting, or filter debouncing manually.

```typescript
// Component setup
@Component({
  imports: [TableModule, TableStateDirective],
  providers: [TableState], // scoped to this component
})
export class ProductsComponent implements OnInit {
  readonly productsTable = inject(TableState<ProductDto>);

  ngOnInit() {
    this.productsTable
      .withFilter(this.filterForm)
      .connectSource((f, args) => this.api.getProducts(f.categoryId, ...args));
  }
}
```

- `withFilter(form).connectSource((criteria, args) => ...)` — for tables with filter criteria
- `connectSource((args) => ...)` — for filter-less tables
- `args` is `[pageNumber, pageSize, orderBy, searchTerm]` — spread as last params to match NSwag signatures

Full usage guide: `angular/src/app/core/ui/TABLE-STATE-USAGE.md`

### Helpers & CoreContext

Use Helper classes instead of PrimeNG services directly:

- `ToastHelper` — wraps `MessageService`, prevents ExpressionChangedAfterItHasBeenCheckedError
- `ConfirmDialogHelper` — signal-based confirm dialogs with type-to-confirm, auto-retry on error
- `GlobalDialogHelper` — global modal management for error/info dialogs

`CoreContext` aggregates frequently-used services into a single injectable facade:

```typescript
readonly core = inject(CoreContext);
// Exposes: core.session, core.busy, core.toast, core.error, core.confirm
// Convenience: core.can('permission'), core.canAny('perm1', 'perm2')
```

### State Management (Signal Stores)

| Store               | Location      | Purpose                                       |
| ------------------- | ------------- | --------------------------------------------- |
| `SessionStore`      | `core/state/` | User, roles, permissions, impersonation       |
| `SubscriptionStore` | `core/state/` | Subscription status, banner severity/message  |
| `NavigationStore`   | `core/state/` | Menu state, breadcrumbs                       |
| `BusyStore`         | `core/ui/`    | Global loading indicator (fed by interceptor) |
| `ErrorStore`        | `core/ui/`    | Global error alerts                           |

### HTTP Interceptors (registered in `app.config.ts`)

1. `credentialsInterceptor` → sets `withCredentials: true`
2. `languageInterceptor` → adds `Accept-Language` header from `LanguageService`
3. `authInterceptor` → handles 401 responses, skips identity endpoints during auth flows
4. `loadingInterceptor` → increments/decrements `BusyStore` request counter
5. `subscriptionStatusInterceptor` → updates `SubscriptionStore` from response headers
6. `errorInterceptor` → global error handling via `ApiErrorHandlerService`

### Internationalization (Transloco)

- Framework: `@jsverse/transloco`
- Languages: `tr-TR` (default), `en-US`, `de-DE`
- Translation files: `angular/public/assets/i18n/{lang}.json`
- Use `injectT()` for signal-reactive translations in components and services:

```typescript
readonly t = injectT();

// Template: {{ t('products.title') }}
// TypeScript: this.t('products.createSuccess')
// With params: this.t('confirm.deleteCount', { count: 5 })
```

### Styling

> **Always consult `docs/DESIGN-SYSTEM.md`** before writing any UI. It defines the canonical patterns for colors (surface tokens, primary gold), components (page header, cards, buttons, tables), and the **error state** and **empty state** standards (Section 17) that every page must follow. Never invent ad-hoc error or empty designs.

- **PrimeNG** for all interactive components (buttons, tables, forms, dialogs, inputs)
- **Tailwind v4** for layout, spacing, colors

```css
@import "tailwindcss";
@import "tailwindcss-primeui";
@import "primeicons/primeicons.css";
```

### API Integration

Backend OpenAPI spec is the source of truth. After backend changes: `dotnet run` → `npm run nswag`.

NSwag client methods return RxJS Observables.

| Scenario                 | Pattern                      |
| ------------------------ | ---------------------------- |
| Load data reactively     | `rxResource`                 |
| Component init data load | `rxResource` or `toSignal()` |
| Simple local UI state    | `signal`                     |
| Derived state            | `computed`                   |
| Synced dependent state   | `linkedSignal`               |
| Create / Update / Delete | `subscribe`                  |
| Navigation after success | `subscribe`                  |
| Form-driven mutation     | `subscribe`                  |

---

## Security

- Defense in depth, least privilege, validate ALL inputs (frontend + backend)
- Never trust client-provided tenant ID — always use `ICurrentUser.TenantId` from auth claims
- `ICurrentUser.TenantId` is **null for SuperAdmin** — always null-check before use (`currentUser.TenantId!.Value` only when `ITenantScoped` guarantees it)
- Every query MUST filter by tenant identifier — EF Core query filters handle this automatically for `ITenantEntity`
- Audit logs must include tenant context
- Backend validation: FluentValidation | Frontend: reactive forms — never trust frontend alone

### Authentication

- ASP.NET Core Identity with **cookie-based auth** (`AddIdentityApiEndpoints`, `?useCookies=true`)
- Cookie: `.KuyumSmart.Auth` | 7-day sliding expiration (active users never forced to re-login)
- Server-side revocation via SecurityStamp — validates every 5 min (password/role changes take effect quickly)
- Dev: `SameSite=None; Secure` (cross-origin localhost) | Prod: `SameSite=Lax`
- Frontend sends `withCredentials: true` on every request (via `credentialsInterceptor`)
- Claims: UserId, TenantId, Roles (TenantAdmin, SuperAdmin)
- SuperAdmin impersonation via runtime claim — preserved across SecurityStamp re-validation

---

## Key Conventions

- **Entities:** PascalCase, singular (`Product`)
- **DTOs:** Suffix with purpose (`ProductDto`, `CreateProductRequest`)
- **Decimal fields:** `HasPrecision(18, 2)` for prices, `(9, 3)` for weights
- **String properties:** Initialize with `= string.Empty;` or configure in EF
- **Indexes:** Add for foreign keys and frequently queried columns. Do not manually add a redundant standalone `HasIndex(e => e.TenantId)` for `ITenantEntity` / `IMayBelongToTenant` entities — `ApplicationDbContext` auto-creates that default index. **Still add explicit indexes when needed for uniqueness or query shape**, e.g. `HasIndex(e => e.TenantId).IsUnique()` or composite indexes such as `HasIndex(e => new { e.TenantId, e.SomeOtherColumn })`.
- **Component files:** kebab-case `.ts` with `templateUrl`, not `.component.ts`

---

## Build & Run

```powershell
.\StartKuyumSmart.ps1        # Full stack (Angular + .NET + Cloudflare Tunnel)
cd backend/Api && dotnet run  # http://localhost:5122
cd angular && npm start       # http://localhost:4201
```

### API Client Regeneration

Run in **separate terminals** — `npm run nswag` in the same terminal as `dotnet run` kills the backend.

```powershell
# Terminal 1
cd backend/Api && dotnet run

# Terminal 2
cd angular && npm run nswag
```

### Never edit manually

`angular/src/app/core/api/api-client.ts` — regenerated by NSwag, manual changes will be lost.

---

**Last Updated:** April 2026 (rev 3) | **Target:** .NET 10 / C# 14 / Angular 21

## Documentation Reference

Deep-dive docs live in `docs/`. Prefer linking over duplicating:

| Doc                                                                      | Covers                                                                                                            |
| ------------------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------- |
| [PROJECT-PLAN-REFERENCE.md](../docs/PROJECT-PLAN-REFERENCE.md)           | Full system reference: entities, endpoints, pricing, image management, label generation, lifecycle, public access |
| [CACHE-SYSTEM.md](../docs/CACHE-SYSTEM.md)                               | Cache architecture, tag registry, invalidation patterns, known gaps                                               |
| [DESIGN-SYSTEM.md](../docs/DESIGN-SYSTEM.md)                             | UI tokens, component patterns, error/empty state standards                                                        |
| [RFID-INVENTORY-SCAN.md](../docs/RFID-INVENTORY-SCAN.md)                 | RFID inventory scan workflow, API endpoints, snapshot logic                                                       |
| [SUBSCRIPTION-BILLING-SYSTEM.md](../docs/SUBSCRIPTION-BILLING-SYSTEM.md) | Plans, access levels, billing lifecycle                                                                           |
| [IMPERSONATION.md](../docs/IMPERSONATION.md)                             | SuperAdmin impersonation flow and session semantics                                                               |
| [CONCURRENT-SESSION-LIMIT.md](../docs/CONCURRENT-SESSION-LIMIT.md)       | Single active session per user (last-login-wins): SessionVersion, validator, frontend takeover handling           |
| [COOKIE-AUTH-MIGRATION.md](../docs/COOKIE-AUTH-MIGRATION.md)             | Cookie auth architecture, SameSite behavior, CSRF rationale, and identity endpoint flow                           |
| [LOGOUT-MECHANISM-REVIEW.md](../docs/LOGOUT-MECHANISM-REVIEW.md)         | End-to-end logout flow, call sites, guards, backend endpoint, known gaps                                          |
| [I18N-GUIDE.md](../docs/I18N-GUIDE.md)                                   | Transloco setup, pluralization, lazy loading                                                                      |
| [FIXED-PRICE-PRICING-MODE.md](../docs/FIXED-PRICE-PRICING-MODE.md)       | FixedCost pricing mode details                                                                                    |
