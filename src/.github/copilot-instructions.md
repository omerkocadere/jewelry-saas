# ⛔ CRITICAL - READ THIS FIRST ⛔

## 🚨 MANDATORY COMPLETION REQUIREMENT 🚨

**YOU MUST NOT FINISH OR RETURN TO THE USER UNTIL:**

- ALWAYS use #context7 MCP Server, #microsoft learn MCP Server and #primeng MCP Server to read relevant documentation. Do this every time you are working with a language, framework, library etc. Never assume that you know the answer as these things change frequently. Your training date is in the past so your knowledge is likely out of date, even if it is a technology you are familiar with.

- Make sure that you address each item. Never finish before ensuring that both backend and frontend compile successfully.

- After you finish, explain in detail what you did and why the changes were necessary.

1. ✅ **Backend compiles successfully** (`dotnet build` from `backend/Api`)
2. ✅ **Frontend compiles successfully** (`npm run build` from `angular`)
3. ✅ **All requested items are addressed**

**NEVER say "this should work" or "you may need to adjust" - VERIFY IT WORKS!**

---

# STRICT SYNTAX REQUIREMENT

## Syntax Rules

- Backend code MUST use **C# 14** syntax.
- Frontend code MUST use **Angular 21** syntax.
- No deprecated or legacy patterns are allowed.

# KuyumSmart - AI Coding Agent Instructions

## Project Overview

**Multi-tenant SaaS** jewelry store management system. Production-grade platform enabling jewelry stores to:

- Upload product images (rings, necklaces, etc.)
- Generate AI-enhanced visuals (background replacement, alternate angles)
- Create marketing content
- Publish to social media (Facebook, Instagram, X)

**Tech Stack**: .NET 10 (Minimal API, EF Core, MediatR, Mapster) + Angular 21 (standalone, PrimeNG, Tailwind v4) + NSwag (type-safe API client)

**B2B Model**: Multiple stores use the same instance with strict data isolation.

## ⚠️ CRITICAL: Auto-Generated Files

**NEVER edit these files manually:**

- `angular/src/app/core/api/api-client.ts` - NSwag generated TypeScript client

**Reason**: These files are regenerated from backend API spec. Manual changes will be lost on next `npm run nswag`.

## Architecture

### Four-Layer Clean Architecture

```
Domain/         → Entities, Result types, base classes (no dependencies)
Application/    → CQRS handlers (MediatR), DTOs, interfaces, 5 pipeline behaviors
Infrastructure/ → EF Core, authentication, caching, external services
Api/            → Minimal API endpoints, extensions, global exception handling
```

**Critical**: Dependencies flow inward (Api → Application → Domain). Infrastructure implements Application interfaces

## Code Quality & Design Principles

Apply the following principles **pragmatically**, not dogmatically:

- **SOLID principles**, **KISS**, **DRY** where they reduce coupling and improve testability
- **Prefer composition over inheritance**
- **Avoid premature abstraction**
- **Keep business logic out of controllers and UI components**

**Critical**: If a principle conflicts with simplicity, explain the trade-off before applying it.

## AI Agent Behavioral Requirements

**Before finalizing any solution:**

- ✅ Ensure both backend and frontend **compile successfully**
- ✅ Avoid speculative or unverified APIs
- ✅ Prefer official SDKs and documented endpoints
- ❌ Never finish with "This should work" or "You may need to adjust"
- ❌ If something is uncertain, explain it explicitly

**Critical**: If a principle conflicts with simplicity, explain the trade-off before applying it.

**Discussion & Review Mode:**

- User suggestions may be incorrect
- For each major decision: discuss pros and cons, explain chosen approach, suggest alternatives
- **Do not blindly agree with user proposals**

## Domain Layer Patterns

### Entity Hierarchy

```csharp
BaseEntity<T>              → Id only
BaseAuditableEntity<T>     → + Created, CreatedBy, LastModified, LastModifiedBy
FullAuditableEntity<T>     → + IsDeleted, DeletedAt, DeletedBy (soft delete)
```

### Result Pattern

**Never throw exceptions for business logic**. Use `Result` or `Result<T>`. Error types: Validation, NotFound, Conflict, Unauthorized, Forbidden, Problem, Failure

### Domain Errors Pattern

**CRITICAL**: Never create errors inline. Always define as static readonly in `{Entity}Errors.cs`.

**Naming**: `{Entity}.{Feature}.{ErrorType}` (e.g., `"Product.Create.InvalidPrice"`, `"PurchaseOrder.Create.ProductNotFound"`)

```csharp
// ✅ CORRECT
public static class ProductErrors
{
    public static readonly Error InvalidPrice = Error.Validation(
        "Product.Create.InvalidPrice", "Product price must be greater than zero.");
}

// ❌ WRONG - inline creation
return Result.Failure<Product>(Error.NotFound("Product.NotFound", "..."));

// API endpoint conversion
return result.Match(Results.Ok, CustomResults.Problem);
```

## Application Layer

### MediatR Pipeline Behaviors

1. UnhandledExceptionBehaviour → Catches/logs exceptions
2. LoggingBehaviour → Logs request/response
3. ValidationBehaviour → FluentValidation, returns ValidationError
4. PerformanceBehaviour → Warns if >500ms
5. CachingBehaviour → Query caching (ICacheableQuery)

### CQRS Pattern

**CRITICAL**: Always use custom interfaces from `Application/Common/Interfaces/Messaging/`, NOT raw MediatR interfaces.

**File Organization**:

- Command/Query + Handler → **same file**
- Validator → **separate file** (`{Command}Validator.cs`)

```csharp
// ✅ Application/Tenants/Create/CreateTenantCommand.cs
public record CreateTenantCommand(string Name) : ICommand<int>;

public class CreateTenantCommandHandler(
    IApplicationDbContext dbContext
) : ICommandHandler<CreateTenantCommand, int> { }

// ✅ Application/Tenants/Create/CreateTenantCommandValidator.cs (separate)
public class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

// ❌ WRONG - Raw MediatR interfaces
public record GetProductQuery(int Id) : IRequest<Result<ProductDto>>;
```

**Available Interfaces**:
| Interface | Returns |
|-----------|------|
| `IQuery<TResponse>` / `IQueryHandler<TQuery, TResponse>` | `Result<TResponse>` |
| `ICommand` / `ICommandHandler<TCommand>` | `Result` |
| `ICommand<TResponse>` / `ICommandHandler<TCommand, TResponse>` | `Result<TResponse>` |

- Use Mapster for entity-to-DTO mapping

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

## API Layer Patterns

### Endpoint Organization (Convention-Based Discovery)

1. Create class inheriting from `EndpointGroupBase` in `Api/Endpoint/`
2. Override `GroupName` property (optional - defaults to class name)
3. Implement `Map(RouteGroupBuilder groupBuilder)` method
4. Define **named static methods** (not lambdas!) for handlers
5. Use custom extension methods: `MapGet()`, `MapPost()`, `MapPut()`, `MapDelete()`

**Example**:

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

**Why named methods?** The extension methods use `handler.Method.Name` for OpenAPI operation names.

### Global Extensions (Applied in Program.cs)

- `AddExceptionHandling()` / `UseExceptionHandling()` - Global exception handler
- `AddSecurity()` / `UseSecurity()` - Authentication/authorization middleware
- `AddOpenApiWithSecurity()` / `UseOpenApiWithSecurity()` - Swagger with auth support
- `AddCorsPolicy()` / `UseCorsPolicy()` - CORS configuration
- `MapEndpoints()` - Auto-discovers and registers all `EndpointGroupBase` classes

## Build & Run

**⚠️ VERIFICATION REQUIRED**: After any code changes, you MUST verify compilation before finishing:

- Backend: `dotnet build` from `backend/Api`
- Frontend: `npm run build` from `angular`
  Check TypeScript compilation (will auto-compile if dev server is running)

```powershell
# Full stack
.\StartKuyumSmart.ps1  # Launches both apps

# Backend only (from backend/Api)
dotnet run  # http://localhost:5122 (Swagger)

# Frontend only (from angular/)
npm start  # http://localhost:4201
```

### API Client Generation (Critical)

**After backend changes, regenerate TypeScript client:**

⚠️ **IMPORTANT**: `dotnet run` and `npm run nswag` must run in **separate terminals**. Running `npm run nswag` in the same terminal as `dotnet run` will terminate the backend process.

```powershell
# Terminal 1 - Start backend (keep running)
cd backend/Api
dotnet run  # http://localhost:5122

# Terminal 2 - Regenerate client (while backend is running)
cd angular
npm run nswag
```

**Config**: `backend/Api/nswag.json` → Output: `angular/src/app/core/api/api-client.ts`

## Key Conventions

- **Entities**: PascalCase, singular (e.g., `Product`)
- **DTOs**: Suffix with purpose (e.g., `ProductDto`, `CreateProductRequest`)
- **Decimal fields**: `HasPrecision(18, 2)` for prices, `(18, 3)` for weights
- **String properties**: Initialize with `= string.Empty;` or configure in EF
- **Indexes**: Add for foreign keys and frequently queried columns

---

## Frontend (Angular) Patterns

### Modern Angular 21 Standalone Architecture

**No NgModules**: All components/services use standalone APIs.

**Key Patterns**:

- **Standalone Components**: `@Component({ imports: [...], standalone: true })` (default)
- **Signal-based Reactivity**: Use `signal()` for state, `computed()` for derived values
- **Functional DI**: Prefer `inject()` function over constructor injection

### Template Separation Rule

**CRITICAL**: Always separate `.html` file. Use `templateUrl: './component.html'`.

### Service vs Helper Pattern

**CRITICAL**: Use **Helper** classes instead of direct PrimeNG services for consistent UX and Turkish localization.

**Helper Classes (Required)**:

- `MessageHelper` - Wraps `MessageService` with Turkish defaults and setTimeout to prevent ExpressionChangedAfterItHasBeenCheckedError
- `ConfirmationHelper` - Wraps `ConfirmationService` with specialized methods (confirmDelete, confirmRemove, confirmAction) and Turkish messages

**Why Helpers?**

- Consistent Turkish messages across the app
- Prevents common Angular change detection errors
- Standardized confirmation dialogs (delete/remove/action)

### Styling System

**Tailwind CSS v4** + **PrimeNG** + **PrimeUI Tailwind Plugin**

```css
/* src/styles.css */
@import "tailwindcss";
@import "tailwindcss-primeui"; /* Tailwind utilities for PrimeNG components */
@import "primeicons/primeicons.css";
```

**Component Styles**: Use Tailwind utilities in templates, component CSS for overrides.

### PrimeNG Component Reference

**CRITICAL**: Before implementing ANY PrimeNG component, use **PrimeNG MCP server** (`mcp_primeng_*` tools) to get official documentation, examples, and API references!

**Use PrimeNG for**: ALL interactive components (buttons, tables, forms, dialogs, menus, inputs)
**Use Tailwind for**: Layout, spacing, colors

### API Integration (Type-Safe)

**NSwag Client**: Auto-generated TypeScript client from backend OpenAPI spec. All methods return **RxJS Observables**.

**Pattern Selection Guide**:
| Scenario | Pattern | Reason |
|----------|----------|--------|
| Load data reactively | `rxResource` | Built-in loading/error states, signal-native |
| Component init data load | `rxResource` or `toSignal()` | Declarative, auto cleanup |
| Simple local UI state | `signal` | Lightweight reactive state |
| Derived state | `computed` | Auto recalculates from signals |
| Synced dependent state | `linkedSignal` | Keeps related signals in sync |
| Create / Update / Delete | `subscribe` | Explicit side effects |
| Navigation after success | `subscribe` | Imperative flow (router, dialog, toast) |
| Form-driven mutation | `subscribe` | One-shot execution pattern |

**Memory Management**: All patterns auto-unsubscribe on component destroy (Angular 21+ handles cleanup).

---

## Cross-Cutting Concerns

### API Contract Synchronization

**Backend-Driven**: Backend OpenAPI spec is the single source of truth.

1. Modify backend endpoint/DTO
2. Run backend (`dotnet run`)
3. Regenerate client (`npm run nswag`)
4. Angular has type-safe access

**Base URL**: `API_BASE_URL` token in `app.config.ts` → `http://localhost:5122`

---

## Security Considerations

**CRITICAL**: Public-facing SaaS - security is paramount.

### Key Principles

- **Defense in Depth**: Multiple security layers
- **Least Privilege**: Minimum required permissions
- **Input Validation**: Validate ALL inputs (frontend + backend)
- **Tenant Isolation**: Strict data isolation between tenants

### Authentication

- ASP.NET Core Identity with Bearer tokens
- Access Token: 1 hour (memory)
- Refresh Token: 14 days (localStorage)
- Server-side revocation via SecurityStamp

### Multi-Tenant Security

**Current Model (MVP)**:

- User.Id is the tenant identifier
- Each Store belongs to a User (StoreOwnerId)

**Tenant Isolation Rules**:

- Every query MUST filter by tenant identifier (User.Id)
- Never trust client-provided tenant ID - derive from auth claims
- Use EF Core query filters for automatic tenant filtering
- Audit logs must include tenant context

### Validation

- **Backend**: FluentValidation for all commands/queries
- **Frontend**: Angular reactive forms
- **Never trust frontend validation alone**

---

## 🔴 FINAL REMINDER

**Before you finish and return to the user:**

1. Did you run `dotnet build` and verify it passes?
2. Did you run `npm run build` and verify TypeScript compilation passes?
3. Did you address ALL items in the user's request?

**If the answer to ANY of these is "No", DO NOT FINISH. Complete those tasks first.**

---

**Last Updated**: February 2026 | **Target Framework**: .NET 10.0
