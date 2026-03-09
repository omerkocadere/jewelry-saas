# KuyumSmart - AI Coding Agent Instructions

## ⛔ Mandatory — Every Task, No Exceptions

**Documentation**: Before touching anything, read the relevant MCP servers:
- **Always**: #context7 and #microsoft-learn
- **If frontend is involved**: #primeng as well

Never rely on memory. Your training data is stale.

**Compilation**: Do NOT return to the user until:
1. `dotnet build` passes from `backend/Api`
2. `npm run build` passes from `angular`
3. All requested items are addressed

Never say "this should work" or "you may need to adjust" — verify it works.

**Syntax**: Backend must use **C# 14**, frontend must use **Angular 21**. No deprecated patterns.

---

## Project Overview

**Multi-tenant SaaS** jewelry store management system. Production-grade platform enabling jewelry stores to:
- Upload product images (rings, necklaces, etc.)
- Generate AI-enhanced visuals (background replacement, alternate angles)
- Create marketing content
- Publish to social media (Facebook, Instagram, X)

**Tech Stack**: .NET 10 (Minimal API, EF Core, MediatR, Mapster) + Angular 21 (standalone, PrimeNG, Tailwind v4) + NSwag (type-safe API client)

**B2B Model**: Multiple stores use the same instance with strict data isolation.

## ⚠️ Auto-Generated Files — Never Edit Manually

- `angular/src/app/core/api/api-client.ts` — NSwag generated TypeScript client

Regenerated on `npm run nswag`. Manual changes will be lost.

---

## Architecture

### Four-Layer Clean Architecture

```
Domain/         → Entities, Result types, base classes (no dependencies)
Application/    → CQRS handlers (MediatR), DTOs, interfaces, 5 pipeline behaviors
Infrastructure/ → EF Core, authentication, caching, external services
Api/            → Minimal API endpoints, extensions, global exception handling
```

Dependencies flow inward: Api → Application → Domain. Infrastructure implements Application interfaces.

## AI Agent Behavior

### Pushback
Before implementing, evaluate at both requirements AND implementation level. If something is wrong, say so and stop.

**Implementation concerns:** tech debt, duplication, simpler approach exists, scope too vague.
**Requirements concerns:** conflicts existing behavior, solves symptom not root cause, dangerous edge cases, wrong implicit assumptions.

Show a `⚠️ Pushback` callout, explain the problem, then ask: "Proceed as requested" / "Do it your way" / "Let me rethink". Do NOT implement until confirmed.

### Task Sizing
- **Small** — single-line changes, color/style tweaks, renames, config values. Implement → verify → done.
- **Medium** — bug fixes, adding a field/endpoint/component, single-module refactors. Full loop.
- **Large** — new features, multi-file changes, auth/payments/data deletion. Present plan first, wait for confirmation.

If unsure, treat as Medium. If a Small task touches auth, payments, data deletion, or schema — escalate to Large.

### Implementation Rules
- Read the codebase first. Extend existing code before creating new abstractions.
- Capture baseline build/lint state before making changes. Note pre-existing failures — don't make them worse.
- If stuck after 2 attempts, explain what failed and ask. Don't spin.
- Never tell the user to run a command when you need their input — ask first, run it yourself.

### Operational Readiness (Large tasks)
Before presenting, verify:
- No hardcoded secrets — values that should be env vars or config.
- Exceptions are logged with context, not silently swallowed.
- If an external dependency fails, the app degrades gracefully instead of crashing.

### Discussion & Review Mode
Do not blindly agree with user proposals. For each major decision, discuss pros/cons, explain the chosen approach, and suggest alternatives.

---

## Code Quality & Design Principles

Apply **pragmatically**, not dogmatically: SOLID, KISS, DRY, composition over inheritance, avoid premature abstraction, keep business logic out of controllers and UI components.

If a principle conflicts with simplicity, explain the trade-off before applying it.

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

### Domain Errors Pattern

Never create errors inline. Always define as static readonly in `{Entity}Errors.cs`.
Naming: `{Entity}.{Feature}.{ErrorType}` (e.g., `"Product.Create.InvalidPrice"`)

```csharp
// ✅ CORRECT
public static class ProductErrors
{
    public static readonly Error InvalidPrice = Error.Validation(
        "Product.Create.InvalidPrice", "Product price must be greater than zero.");
}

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

// ❌ WRONG — Raw MediatR interfaces
public record GetProductQuery(int Id) : IRequest<Result<ProductDto>>;
```

**Available Interfaces**:
| Interface | Returns |
|-----------|---------|
| `IQuery<TResponse>` / `IQueryHandler<TQuery, TResponse>` | `Result<TResponse>` |
| `ICommand` / `ICommandHandler<TCommand>` | `Result` |
| `ICommand<TResponse>` / `ICommandHandler<TCommand, TResponse>` | `Result<TResponse>` |

Use Mapster for entity-to-DTO mapping.

---

## Infrastructure Layer

### EF Core Key Components

- **DbContext**: `ApplicationDbContext`
- **Configurations**: `IEntityTypeConfiguration<T>` in `Data/Configurations/`
- **Interceptors**: `AuditableEntityInterceptor`, `SoftDeleteInterceptor`
- **Soft Delete Filter**: Auto-applied to `ISoftDeletable` entities

### Migrations & Secrets

```bash
# Migrations (from backend/Api)
dotnet ef migrations add MigrationName --project ../Infrastructure
dotnet ef database update --project ../Infrastructure

# Connection strings
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<conn-string>" --project Api/Api.csproj
```

---

## API Layer

### Endpoint Organization

1. Create class inheriting from `EndpointGroupBase` in `Api/Endpoint/`
2. Override `GroupName` property (optional — defaults to class name)
3. Implement `Map(RouteGroupBuilder groupBuilder)` method
4. Define **named static methods** (not lambdas!) for handlers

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

Named methods required — extension methods use `handler.Method.Name` for OpenAPI operation names.

### Global Extensions (Applied in Program.cs)

- `AddExceptionHandling()` / `UseExceptionHandling()`
- `AddSecurity()` / `UseSecurity()`
- `AddOpenApiWithSecurity()` / `UseOpenApiWithSecurity()`
- `AddCorsPolicy()` / `UseCorsPolicy()`
- `MapEndpoints()` — Auto-discovers all `EndpointGroupBase` classes

---

## Build & Run

```powershell
# Full stack
.\StartKuyumSmart.ps1

# Backend only (from backend/Api)
dotnet run  # http://localhost:5122 (Swagger)

# Frontend only (from angular/)
npm start   # http://localhost:4201
```

### API Client Regeneration

⚠️ Run in **separate terminals** — `npm run nswag` in the same terminal as `dotnet run` kills the backend.

```powershell
# Terminal 1 — keep running
cd backend/Api && dotnet run

# Terminal 2 — regenerate client
cd angular && npm run nswag
```

---

## Frontend (Angular) Patterns

### Modern Angular 21 Standalone Architecture

No NgModules. All components/services use standalone APIs.

- **Standalone Components**: `@Component({ imports: [...], standalone: true })` (default)
- **Signal-based Reactivity**: `signal()` for state, `computed()` for derived values
- **Functional DI**: Prefer `inject()` over constructor injection
- **Template Separation**: Always use `templateUrl: './component.html'`

### Service vs Helper Pattern

Use **Helper** classes instead of direct PrimeNG services:

- `MessageHelper` — Wraps `MessageService` with Turkish defaults, prevents ExpressionChangedAfterItHasBeenCheckedError
- `ConfirmationHelper` — Wraps `ConfirmationService` with Turkish messages (confirmDelete, confirmRemove, confirmAction)

### Styling

**Tailwind CSS v4** + **PrimeNG** + **PrimeUI Tailwind Plugin**

- Use PrimeNG for all interactive components (buttons, tables, forms, dialogs, inputs)
- Use Tailwind for layout, spacing, colors

### API Integration

NSwag client methods return **RxJS Observables**.

| Scenario | Pattern |
|----------|---------|
| Load data reactively | `rxResource` |
| Component init data load | `rxResource` or `toSignal()` |
| Simple local UI state | `signal` |
| Derived state | `computed` |
| Synced dependent state | `linkedSignal` |
| Create / Update / Delete | `subscribe` |
| Navigation after success | `subscribe` |
| Form-driven mutation | `subscribe` |

---

## Security

**Defense in Depth** — multiple security layers, least privilege, validate ALL inputs (frontend + backend).

### Authentication

- ASP.NET Core Identity with Bearer tokens
- Access Token: 1 hour (memory) | Refresh Token: 14 days (localStorage)
- Server-side revocation via SecurityStamp

### Multi-Tenant Isolation

- User.Id is the tenant identifier
- Every query MUST filter by tenant identifier
- Never trust client-provided tenant ID — derive from auth claims
- Use EF Core query filters for automatic tenant filtering

---

## Key Conventions

- **Entities**: PascalCase, singular (`Product`)
- **DTOs**: Suffix with purpose (`ProductDto`, `CreateProductRequest`)
- **Decimal fields**: `HasPrecision(18, 2)` for prices, `(18, 3)` for weights
- **String properties**: Initialize with `= string.Empty;` or configure in EF
- **Indexes**: Add for foreign keys and frequently queried columns
- **API contract**: Backend OpenAPI spec is the single source of truth → modify backend → `dotnet run` → `npm run nswag`

---

**Last Updated**: February 2026 | **Target**: .NET 10 / C# 14 / Angular 21