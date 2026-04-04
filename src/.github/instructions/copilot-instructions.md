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
5. CachingBehaviour → Query caching (ICacheableQuery)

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

Use Mapster for entity-to-DTO mapping.

---

## Infrastructure Layer

### EF Core

- **DbContext:** `ApplicationDbContext`
- **Configurations:** `IEntityTypeConfiguration<T>` in `Data/Configurations/`
- **Interceptors:** `AuditableEntityInterceptor`, `SoftDeleteInterceptor`
- **Soft Delete Filter:** Auto-applied to `ISoftDeletable` entities

### Migrations & Secrets

```bash
# From backend/Api
dotnet ef migrations add MigrationName --project ../Infrastructure
dotnet ef database update --project ../Infrastructure
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<conn-string>" --project Api/Api.csproj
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

    public void Map(RouteGroupBuilder group)
    {
        group.MapGet(GetProduct, "{id}");
        group.MapPost(CreateProduct);
    }

    static async Task<IResult> GetProduct(int id, IMediator mediator)
    {
        var result = await mediator.Send(new GetProductQuery(id));
        return result.Match(
            onSuccess: product => TypedResults.Ok(product),
            onFailure: CustomResults.Problem
        );
    }
}
```

### Global Extensions (Program.cs)

- `AddExceptionHandling()` / `UseExceptionHandling()`
- `AddSecurity()` / `UseSecurity()`
- `AddOpenApiWithSecurity()` / `UseOpenApiWithSecurity()`
- `AddCorsPolicy()` / `UseCorsPolicy()`
- `MapEndpoints()` — auto-discovers all `EndpointGroupBase` classes

---

## Frontend (Angular 21)

### Key Patterns

- **Standalone components** — no NgModules
- **Signal-based reactivity** — `signal()` for state, `computed()` for derived values
- **Functional DI** — prefer `inject()` over constructor injection
- **Template separation** — always use `templateUrl: './component.html'`

### Helpers

Use Helper classes instead of PrimeNG services directly:

- `MessageHelper` — wraps `MessageService` with Turkish defaults, prevents ExpressionChangedAfterItHasBeenCheckedError
- `ConfirmationHelper` — wraps `ConfirmationService` with Turkish messages (confirmDelete, confirmRemove, confirmAction)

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

- ASP.NET Core Identity with Bearer tokens
- Access Token: 1 hour (memory) | Refresh Token: 14 days (localStorage)
- Server-side revocation via SecurityStamp

---

## Key Conventions

- **Entities:** PascalCase, singular (`Product`)
- **DTOs:** Suffix with purpose (`ProductDto`, `CreateProductRequest`)
- **Decimal fields:** `HasPrecision(18, 2)` for prices, `(18, 3)` for weights
- **String properties:** Initialize with `= string.Empty;` or configure in EF
- **Indexes:** Add for foreign keys and frequently queried columns

---

## Build & Run

```powershell
.\StartKuyumSmart.ps1        # Full stack
cd backend/Api && dotnet run # http://localhost:5122
cd angular && npm start      # http://localhost:4201
```

### API Client Regeneration

⚠️ Run in **separate terminals** — `npm run nswag` in the same terminal as `dotnet run` kills the backend.

```powershell
# Terminal 1
cd backend/Api && dotnet run

# Terminal 2
cd angular && npm run nswag
```

### ⚠️ Never edit manually

`angular/src/app/core/api/api-client.ts` — regenerated by NSwag, manual changes will be lost.

---

**Last Updated:** February 2026 | **Target:** .NET 10 / C# 14 / Angular 21
