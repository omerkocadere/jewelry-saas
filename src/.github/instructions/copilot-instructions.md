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

Before modifying any layer, read its README: `backend/Domain/README.md` | `backend/Application/README.md` | `backend/Infrastructure/README.md` | `backend/Api/README.md`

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

### Result Pattern

Never throw exceptions for business logic. Use `Result` or `Result<T>`.
Error types: Validation, NotFound, Conflict, Unauthorized, Forbidden, Problem, Failure

### Domain Errors

Never create errors inline. Always define as `static readonly` in `{Entity}Errors.cs`.
Naming: `{Entity}.{Feature}.{ErrorType}` (e.g. `"Product.Create.InvalidPrice"`)

**Domain `DeveloperMessage` must always be in English.** It is the developer-facing fallback used by `ILocalizer` when no `AppTranslations` key is found. User-facing localized messages belong in `AppTranslations.{tr|en|de}.json`, keyed by `Error.Code`. Never put Turkish or other language strings in domain error definitions.

```csharp
// ✅ CORRECT
public static class ProductErrors
{
    public static readonly Error InvalidPrice = Error.Validation(
        "Product.Create.InvalidPrice", "Product price must be greater than zero."); // English fallback
}
// ✅ Localized user-facing message goes in AppTranslations.tr.json:
// "Product.Create.InvalidPrice": "Ürün fiyatı sıfırdan büyük olmalıdır."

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

### Caching

- `ICacheableQuery` — marks queries as cacheable (`CacheKey`, `Expiration`, `Tags`)
- `ICacheInvalidatingCommand` — tags to invalidate after successful command
- Tenant-scoped queries (`ITenantScoped`) get automatic prefixed keys: `"t:{tenantId}:{key}"`
- Default TTL: 30 minutes (L2 cache)

Use Mapster for entity-to-DTO mapping.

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

```bash
# From backend/Api
dotnet ef migrations add MigrationName --project ../Infrastructure --startup-project .
dotnet ef database update --project ../Infrastructure --startup-project .
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<conn-string>" --project Api.csproj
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

### Global Extensions (Program.cs)

- `AddExceptionHandling()` / `UseExceptionHandling()`
- `AddSecurity()` / `UseSecurity()`
- `AddOpenApiWithSecurity()` / `UseOpenApiWithSecurity()`
- `AddCorsPolicy()` / `UseCorsPolicy()`
- `MapEndpoints()` — auto-discovers all `EndpointGroupBase` classes

SPA hosting: Angular builds to `backend/Api/wwwroot`, served via StaticFiles middleware with fallback to `index.html`.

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

| Store               | Location       | Purpose                                      |
| ------------------- | -------------- | -------------------------------------------- |
| `SessionStore`      | `core/state/`  | User, roles, permissions, impersonation       |
| `SubscriptionStore` | `core/state/`  | Subscription status, banner severity/message  |
| `NavigationStore`   | `core/state/`  | Menu state, breadcrumbs                       |
| `BusyStore`         | `core/ui/`     | Global loading indicator (fed by interceptor) |
| `ErrorStore`        | `core/ui/`     | Global error alerts                           |

### HTTP Interceptors (registered in `app.config.ts`)

1. `credentialsInterceptor` → sets `withCredentials: true`
2. `languageInterceptor` → adds `Accept-Language` header from `LanguageService`
3. `authInterceptor` → adds `Authorization: Bearer` token, handles 401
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
- Never trust client-provided tenant ID — derive from auth claims
- Every query MUST filter by tenant identifier (User.Id)
- Use EF Core query filters for automatic tenant filtering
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
- **Indexes:** Add for foreign keys and frequently queried columns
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

**Last Updated:** April 2026 | **Target:** .NET 10 / C# 14 / Angular 21
