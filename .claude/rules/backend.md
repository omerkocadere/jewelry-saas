---
paths:
  - "src/backend/**"
---

# Backend Rules (.NET 10 / Clean Architecture)

Loads when working under `src/backend/**`. Core conventions (skills, MCP, build/verify) live in `.claude/CLAUDE.md`.

Dependencies flow inward: Api → Application → Domain. Infrastructure implements Application interfaces.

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

| Role           | Scope        | Notes                                              |
| -------------- | ------------ | -------------------------------------------------- |
| `SuperAdmin`   | Cross-tenant | Bypasses tenant filter, can impersonate any tenant |
| `TenantAdmin`  | Own tenant   | Full access within tenant                          |
| `StockOfficer` | Own store    | View/create/delete products in assigned store only |
| `StoreStaff`   | Own store    | Read-only within assigned store                    |

Store-scoped roles (`StockOfficer`, `StoreStaff`) are constrained to their assigned store — the tenant filter alone won't scope to a store, so **enforce store ownership in the handler**.

### Result Pattern & Errors

Never throw for business logic — use `Result` / `Result<T>`. API conversion: `return result.Match(Results.Ok, CustomResults.Problem);`

Never create errors inline. Define as `static readonly` (or factory method for dynamic values) in `{Entity}Errors.cs`, named `{Entity}.{Feature}.{ErrorType}`. **`DeveloperMessage` is always English** — it's the `ILocalizer` fallback; user-facing localized strings live in `AppTranslations.*.json` keyed by `Error.Code`. Positional args (`{0}`) are substituted by `ILocalizer`.

```csharp
public static readonly Error CreateStoreNotFound = Error.NotFound("Product.Create.StoreNotFound", "Store not found.");
public static Error NotFound(int id) => Error.NotFound("Product.Get.NotFound", "Product with ID {0} was not found.", id);
```

Pick the factory matching the HTTP semantic: `Error.Validation`/`Error.Problem` → 400, `Error.NotFound` → 404, `Error.Conflict` → 409, `Error.Unauthorized` → 401, `Error.Forbidden` → 403, `Error.PaymentRequired` → 402, `Error.Failure` → 500, `Error.ServiceUnavailable` → 503.

**`Error.Conflict` vs `Error.PaymentRequired`** — both are 4xx "the request is fine but can't proceed right now," but for different reasons. `Conflict` (409) is for state conflicts: the target resource already exists, was already processed, or its current state is incompatible with the request (e.g. `AiStudioErrors.AlreadyUpscaled` — a 4K master can't be upscaled again). `PaymentRequired` (402) is for quota/balance shortfalls where the caller must pay or top up before retrying (e.g. `CreditErrors.InsufficientBalance`) — do not reuse `Conflict` for this just because both return 4xx.

---

## Application Layer

### MediatR Pipeline (order, in `Application/DependencyInjection.cs`)

1. **Logging** → request/response
2. **Validation** → FluentValidation, returns ValidationError
3. **TenantValidation** → blocks non-SuperAdmin without TenantId before cache/handler
4. **ModuleGate** → `IRequiresModule`; blocks if the tenant's plan lacks the required `TenantModules` flag (reads the cached `ISubscriptionStatusService`, never a raw DB hit)
5. **Performance** → warns if >500ms
6. **Caching** → `ICacheableQuery`; skips SuperAdmin (no TenantId to prefix the key)
7. **CacheInvalidation** → tag-based invalidation after command success

### CQRS

Use custom interfaces from `Application/Common/Interfaces/Messaging/`, **not** raw MediatR (`IRequest`). Command/Query + Handler go in the **same file**; Validator in a **separate** `{Command}Validator.cs`.

| Interface (+ matching Handler) | Returns             |
| ------------------------------ | ------------------- |
| `IQuery<TResponse>`            | `Result<TResponse>` |
| `ICommand`                     | `Result`            |
| `ICommand<TResponse>`          | `Result<TResponse>` |

```csharp
public record CreateTenantCommand(string Name) : ICommand<int>;
public class CreateTenantCommandHandler(IApplicationDbContext db) : ICommandHandler<CreateTenantCommand, int> { }
```

**`ITenantScoped`** — apply to the **command/query only**, never the handler. Behaviors check the request type at runtime; the handler marker has no effect.

```csharp
public sealed record CreateProductCommand : ICommand<int>, ITenantScoped, ICacheInvalidating { ... }
```

**`IRequiresModule`** — same shape, for commands/queries gated behind a subscription module (`TenantModules` flag). Implement only `RequiredModule`; `ModuleGateBehaviour` checks it automatically before the handler runs and resolves the "not enabled" error itself from a fixed 1:1 map keyed on the module (add the module→error pair in `ModuleGateBehaviour.ModuleNotEnabledError` — commands never declare it). Prefer an explicit interface implementation so the gate metadata stays off the JSON/OpenAPI surface (same as `ICacheInvalidating`).

```csharp
public sealed record CreateAiStudioJobCommand(...) : ICommand<int>, ITenantScoped, IRequiresModule
{
    TenantModules IRequiresModule.RequiredModule => TenantModules.AiStudio;
}
```

**Validators** can inject services (FluentValidation DI). Use `localizer["Code"]` for `WithName`/`WithMessage`, `localizer.Format("Key", args)` for parameterized messages.

### Caching

- `ICacheableQuery` (`CacheKey`, `Expiration`, `Tags`) · `ICacheInvalidating` (tags to invalidate) · default TTL 30 min (L2).
- `ITenantScoped` queries get auto-prefixed keys `t:{tenantId}:{key}`.
- **Always use constants from `Application/Common/CacheTags.cs`** — never inline tag strings; add the constant first for a new cacheable aggregate.
- Mapster for entity → DTO mapping.

> Full cache architecture, tag registry, invalidation, known gaps → **[docs/CACHE-SYSTEM.md](../../docs/CACHE-SYSTEM.md)**.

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

Endpoint groups implement the `IEndpointGroup` interface (`Api/Common/IEndpointGroup.cs`) in `Api/Endpoints/`; class name → URL prefix (`Products` → `/api/Products`). Override the `static virtual string? RoutePrefix` to differ, including nested paths (`/api/TodoLists/{todoListId}/TodoItems`). Implement `static void Map(RouteGroupBuilder)`. Use **named static methods, not lambdas** (required for OpenAPI operation names). `MapEndpoints()` auto-discovers all groups.

```csharp
public class Products : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder) => groupBuilder.MapGet(GetProduct, "{id}");
    static async Task<IResult> GetProduct(int id, ISender sender) =>
        (await sender.Send(new GetProductQuery(id))).Match(Results.Ok, CustomResults.Problem);
}
```

**Authorization** — use named constants from `SecurityExtensions`, never inline role strings:

| Policy                              | Allowed                                       | Use for                               |
| ----------------------------------- | --------------------------------------------- | ------------------------------------- |
| `.RequireAuthorization()`           | Any authenticated user                        | Read-only, all roles                  |
| `TenantAdminPolicy`                 | `TenantAdmin`                                 | Tenant write operations               |
| `TenantAdminOrSuperAdminPolicy`     | `TenantAdmin` or `SuperAdmin`                 | Trash, restore, bulk ops              |
| `CanManageStorePolicy`              | `TenantAdmin` or `StockOfficer`               | Inventory/transfer writes (store mgmt)|
| `CanManageStoreOrSuperAdminPolicy`  | + `SuperAdmin`                                | Store-scoped ops admins must reach    |
| `AnyTenantRolePolicy`               | Any tenant role (incl. `StoreStaff`)          | All store personnel; enforce ownership in handler |
| `SuperAdminPolicy`                  | `SuperAdmin`                                  | Platform admin ops                    |
| `.AllowAnonymous()`                 | Anyone                                        | Public endpoints (scan)               |

> **`[FromForm]` endpoints must always call `.DisableAntiforgery()`.** .NET 8+ marks them as requiring antiforgery; without it the app throws at startup since KuyumSmart deliberately omits `UseAntiforgery()` (CSRF handled by `SameSite=Lax` cookies). Revisit if `UseAntiforgery()` is ever added. Rationale: `docs/COOKIE-AUTH-MIGRATION.md`.

SPA hosting: Angular builds to `src/backend/Api/wwwroot`, served via StaticFiles with `index.html` fallback.

---

## Conventions

- **Entities** PascalCase singular (`Product`); **DTOs** suffixed by purpose (`ProductDto`, `CreateProductRequest`).
- **Decimal precision:** `HasPrecision(18, 2)` prices, `(9, 2)` weights (gram — jeweler's scale reads 2 decimals; never 3). Computed pure-metal (has) grams may be rounded to 3 in memory, but stored weight columns are always `(9, 2)`. **Strings:** init `= string.Empty;` or configure in EF.
- **Indexes:** don't add a standalone `HasIndex(e => e.TenantId)` for tenant entities — `ApplicationDbContext` auto-creates it. Do add explicit unique/composite indexes for uniqueness or query shape, e.g. filtered unique `HasIndex(...).HasFilter("[Status] = 1").IsUnique()`.
- **Enum default:** with `HasDefaultValue(MyEnum.NonZero)`, also call `.HasSentinel(MyEnum.NonZero)` or EF emits a sentinel warning.
