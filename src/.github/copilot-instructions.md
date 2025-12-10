# KuyumSmart - AI Coding Agent Instructions

## Project Overview

**Multi-tenant SaaS** jewelry store management system - B2B SaaS platform where multiple stores use the same instance with isolated data.

**Tech Stack**: .NET 10 (Minimal API, EF Core, MediatR, Mapster) + Angular 21 (standalone, PrimeNG, Tailwind v4) + NSwag (type-safe API client)

## Architecture

### Four-Layer Clean Architecture

```
Domain/         → Entities, Result types, base classes (no dependencies)
Application/    → CQRS handlers (MediatR), DTOs, interfaces, 5 pipeline behaviors
Infrastructure/ → EF Core, authentication, caching, external services
Api/            → Minimal API endpoints, extensions, global exception handling
```

**Critical**: Dependencies flow inward (Api → Application → Domain). Infrastructure implements Application interfaces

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

```powershell
# Full stack
.\StartKuyumSmart.ps1  # Launches both apps

# Backend only (from backend/Api)
dotnet run  # http://localhost:5122 (Swagger)

# Frontend only (from angular/)
ng serve  # http://localhost:4200
```

### API Client Generation (Critical)

**After backend changes, regenerate TypeScript client:**

```powershell
cd angular
npm run nswag  # Backend must be running!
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

### Application Bootstrap

**Entry Point**: `angular/src/main.ts` → `angular/src/app/app.config.ts`

```typescript
// app.config.ts - All providers registered here
export const appConfig: ApplicationConfig = {
  providers: [
    provideRouter(routes),
    provideHttpClient(), // Modern standalone API (replaces HttpClientModule)
    provideAnimationsAsync(),
    providePrimeNG({ theme: { preset: Aura } }),
    { provide: API_BASE_URL, useValue: "http://localhost:5122" }, // NSwag clients use this
  ],
};
```

**No `app.module.ts`**: Angular 21 uses `ApplicationConfig` with provider functions.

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

**CRITICAL**: Before implementing ANY PrimeNG component, fetch `https://primeng.org/{component}.md` first!

⚠️ **ALWAYS USE `.md` EXTENSION** - `https://primeng.org/table.md` NOT `/table`

**Use PrimeNG for**: ALL interactive components (buttons, tables, forms, dialogs, menus, inputs)
**Use Tailwind for**: Layout, spacing, colors

### API Integration (Type-Safe)

```typescript
import { Component, inject, signal } from "@angular/core";
import { ProductsClient } from "./core/api/api-client";

@Component({
  selector: "app-products",
  imports: [CommonModule],
  template: `...`,
})
export class ProductsComponent {
  private productsClient = inject(ProductsClient); // Modern DI
  products = signal<Product[]>([]); // Signal-based state

  ngOnInit() {
    this.productsClient.getProductByShortCode("ABC").subscribe({
      next: (product) => this.products.set([product]),
      error: (err: ApiException) => console.error(err.status, err.message),
    });
  }
}
```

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

**Last Updated**: December 2025 | **Target Framework**: .NET 10.0
