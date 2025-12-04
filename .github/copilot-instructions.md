# KuyumSmart - AI Coding Agent Instructions

## Project Overview

KuyumSmart is a **multi-tenant SaaS** jewelry store management system with .NET 10 backend and Angular 21 frontend.

**Product Type**: B2B SaaS - Multiple jewelry stores (tenants) use the same application instance with isolated data.

**Architecture**: Clean Architecture with vertical slice organization, functional error handling, and type-safe API contract generation.

**Tech Stack**:

- Backend: .NET 10, Minimal API, EF Core 10, SQL Server, MediatR, Mapster
- Frontend: Angular 21 (standalone), PrimeNG, Tailwind CSS v4, RxJS 7.8
- API Contract: NSwag (OpenAPI → TypeScript client generation)

## Architecture & Project Structure

### Monorepo Layout

```
backend/     → .NET 10 Clean Architecture (4 projects)
angular/     → Angular 21 standalone SPA
StartKuyumSmart.ps1  → Launches both apps in Windows Terminal
```

### Backend: Four-Layer Clean Architecture

```
Domain/         → Core entities, Result types, base classes (no dependencies)
Application/    → CQRS handlers (MediatR), DTOs, interfaces, behaviors
Infrastructure/ → EF Core, authentication, caching, external services
Api/            → Minimal API endpoints, extensions, global exception handling
```

**Critical Pattern**: Dependencies flow inward (Api → Application → Domain). Infrastructure implements Application interfaces.

### Dependency Injection Flow

- `Application/DependencyInjection.cs`: Registers MediatR, Mapster, FluentValidation, and 5 pipeline behaviors
- `Infrastructure/DependencyInjection.cs`: Registers DbContext, authentication, caching services
- `Api/Program.cs`: Calls `.AddApplication()`, `.AddInfrastructure()`, then adds custom extensions

## Domain Layer Patterns

### Entity Hierarchy

All entities inherit from one of these base classes:

```csharp
BaseEntity<T>              → Just Id property
BaseAuditableEntity<T>     → Adds Created, CreatedBy, LastModified, LastModifiedBy
FullAuditableEntity<T>     → Adds IsDeleted, DeletedAt, DeletedBy (soft delete)
```

**Example**: `Product : FullAuditableEntity<int>` (or `PurchaseOrder : FullAuditableEntity<Guid>`)

### Result Pattern (Functional Error Handling)

Never throw exceptions for business logic failures. Use `Result` or `Result<T>`:

```csharp
// In handlers/services
public Result<Product> GetProduct(int id)
{
    var product = _db.Products.Find(id);
    if (product is null)
        return Result.Failure<Product>(ProductErrors.NotFound);

    return Result.Success(product);
}
```

**Error Types**: Validation, NotFound, Conflict, Unauthorized, Forbidden, Problem, Failure

### Domain Errors Pattern

**CRITICAL**: Never create errors inline using `Error.NotFound()` or similar methods. Always define errors as static readonly fields in domain-specific error classes.

#### Error Code Naming Convention (Hierarchical & Traceable)

Use hierarchical naming for precise log tracing: `{Entity}.{Feature}.{ErrorType}`

```csharp
// ✅ CORRECT - Define in Domain/{Context}/{Entity}Errors.cs
public static class ProductErrors
{
    // Feature-specific errors - always include the feature/operation context
    public static readonly Error InvalidPrice = Error.Validation(
        "Product.Create.InvalidPrice",
        "Product price must be greater than zero."
    );

    public static readonly Error StockInsufficient = Error.Problem(
        "Product.Stock.Insufficient",
        "Insufficient stock quantity."
    );
}

public static class PurchaseOrderErrors
{
    // Context-specific: when creating purchase order, product not found
    public static readonly Error ProductNotFound = Error.NotFound(
        "PurchaseOrder.Create.ProductNotFound",
        "The specified product for the order was not found."
    );
}

// ✅ Usage in handlers
return Result.Failure<Product>(ProductErrors.InvalidPrice);

// ❌ WRONG - Never do this (inline error creation)
return Result.Failure<Product>(Error.NotFound("Product.NotFound", "Product not found"));

// ❌ WRONG - Too generic, can't trace to specific feature
public static readonly Error NotFound = Error.NotFound("Product.NotFound", "...");
```

**Benefits**:

- **Pinpoint Debugging**: When you see `"Product.Create.InvalidPrice"` in logs, you go directly to the related code
- **Hierarchical Organization**: Entity → Feature → Error Type structure
- **Centralized & Reusable**: Single definition, multiple usage points
- **Compile-time Safety**: All usages update automatically when refactoring
- **No Duplication**: No need to write the same error message in multiple places

**In API endpoints**, convert Results to IResult using `CustomResults.Problem()` or `ResultExtensions.Match()`:

```csharp
static async Task<IResult> GetProduct(int id, IMediator mediator)
{
    var result = await mediator.Send(new GetProductQuery(id));
    return result.Match(Results.Ok, CustomResults.Problem);
}
```

## Application Layer Patterns

### MediatR Pipeline Behaviors (Runs in Order)

1. `UnhandledExceptionBehaviour` - Catches and logs unhandled exceptions
2. `LoggingBehaviour` - Logs request/response with user context
3. `ValidationBehaviour` - Runs FluentValidation validators, returns ValidationError
4. `PerformanceBehaviour` - Warns if requests take >500ms
5. `CachingBehaviour` - Implements query caching (if handler implements `ICacheableQuery`)

### CQRS Pattern

**CRITICAL**: Always use custom interfaces from `Application/Common/Interfaces/Messaging/`, NOT raw MediatR interfaces.

**File Organization**: Keep Command/Query and its Handler in the **same file**. This improves cohesion and makes navigation easier.

**Validator Organization**: Validators must be in **separate files** from their Command/Query. Name the file `{CommandName}Validator.cs` in the same folder.

```csharp
// ✅ CORRECT - Command and Handler in same file: Application/Tenants/Create/CreateTenantCommand.cs
public record CreateTenantCommand(string Name) : ICommand<int>;

public class CreateTenantCommandHandler(
    IApplicationDbContext dbContext
) : ICommandHandler<CreateTenantCommand, int>
{
    public async Task<Result<int>> Handle(CreateTenantCommand request, CancellationToken cancellationToken)
    {
        // Implementation
    }
}

// ✅ CORRECT - Validator in separate file: Application/Tenants/Create/CreateTenantCommandValidator.cs
public class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

// ✅ CORRECT - Query and Handler in same file: Application/Products/GetProduct.cs
public record GetProductQuery(int Id) : IQuery<ProductDto>;

public class GetProductQueryHandler(
    IApplicationDbContext dbContext
) : IQueryHandler<GetProductQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(GetProductQuery request, CancellationToken cancellationToken)
    {
        // Implementation
    }
}

// ❌ WRONG - Validator in same file as Command
public record CreateTenantCommand(string Name) : ICommand<int>;
public class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand> { }  // Should be separate file!
public class CreateTenantCommandHandler : ICommandHandler<CreateTenantCommand, int> { }

// ❌ WRONG - Separate files for Command and Handler
// CreateProductCommand.cs
// CreateProductCommandHandler.cs

// ❌ WRONG - Never use raw MediatR interfaces
public record GetProductQuery(int Id) : IRequest<Result<ProductDto>>;
public class GetProductQueryHandler : IRequestHandler<GetProductQuery, Result<ProductDto>> { }
```

**Available Interfaces**:
| Interface | Purpose | Returns |
|-----------|---------|---------|
| `IQuery<TResponse>` | Read operations | `Result<TResponse>` |
| `IQueryHandler<TQuery, TResponse>` | Query handler | `Result<TResponse>` |
| `ICommand` | Write operations (no return value) | `Result` |
| `ICommand<TResponse>` | Write operations (with return value) | `Result<TResponse>` |
| `ICommandHandler<TCommand>` | Command handler (no return) | `Result` |
| `ICommandHandler<TCommand, TResponse>` | Command handler (with return) | `Result<TResponse>` |

- **Commands**: Mutate state, return `Result` or `Result<T>`
- **Queries**: Read-only, return `Result<T>` or DTOs
- Use Mapster for entity-to-DTO mapping (register mappings in `Application/Common/Mappings/`)

## Infrastructure Layer Patterns

### Entity Framework Core Setup

- **DbContext**: `ApplicationDbContext` - registers `DbSet<T>` properties for aggregate roots
- **Configurations**: Create `IEntityTypeConfiguration<T>` in `Data/Configurations/` for each entity
  - Example: `ProductConfiguration` maps `Id` to `UrunId` column, sets precision for decimals
- **Interceptors**:
  - `AuditableEntityInterceptor` - Auto-fills Created/Modified timestamps
  - `SoftDeleteInterceptor` - Sets IsDeleted=true instead of deleting
- **Soft Delete Query Filter**: Automatically applied to all `ISoftDeletable` entities (filters `IsDeleted == false`)

### Migrations

```bash
# From backend/Api directory
dotnet ef migrations add MigrationName --project backend/Infrastructure --startup-project backend/Api
dotnet ef database update --project backend/Infrastructure --startup-project backend/Api
```

### Connection Strings (User Secrets)

```bash
dotnet user-secrets init --project backend/Api/Api.csproj
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<connection-string>" --project backend/Api/Api.csproj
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

### Global Usings (Api/GlobalUsings.cs)

Pre-imported in all Api files:

```csharp
global using KuyumSmart.Api.Common;
global using KuyumSmart.Application;
global using KuyumSmart.Domain.Common;
global using KuyumSmart.Infrastructure;
global using MediatR;
```

## Build & Run Commands

### Full Stack Development

```powershell
# Start both apps (from workspace root)
.\StartKuyumSmart.ps1  # Opens Angular (ng serve) + Backend (dotnet watch) in separate terminals
```

### Backend Only

```powershell
# From backend/ directory
dotnet build KuyumSmart.slnx
dotnet run --project Api

# Or from backend/Api directory
dotnet run
```

**Launch Profiles**:

- **http**: `http://localhost:5122` - Opens Swagger
- **https**: `https://localhost:7014` - Opens Swagger (SSL)

### Frontend Only

```powershell
# From angular/ directory
npm install --legacy-peer-deps  # First time only
ng serve  # Runs at http://localhost:4200
```

### API Client Generation (Critical Integration Point)

**IMPORTANT**: After modifying backend endpoints, regenerate TypeScript clients:

```powershell
# Backend must be running!
cd angular
npm run nswag  # Calls nswag.json, outputs to src/app/core/api/api-client.ts
```

**Configuration**: `backend/Api/nswag.json`

- Runtime: `Net100` (.NET 10)
- Source: `http://localhost:5122/openapi/v1.json` (backend must be running)
- Template: `Angular` (uses HttpClient, DI, RxJS 7.8)
- Output: `angular/src/app/core/api/api-client.ts`
- Type Style: `Interface` (DTOs as interfaces, not classes)

**When to regenerate**:

- Added/modified endpoints in backend
- Changed DTOs/request/response models
- Updated OpenAPI metadata

**See**: `backend/Api/NSWAG-SETUP.md` for detailed NSwag configuration explanation

### Package Management

- **Centralized Package Versions**: `Directory.Packages.props` defines all package versions
- **Global Settings**: `Directory.Build.props` sets `net10.0`, `ImplicitUsings`, `Nullable`

## Key Conventions

### Naming

- **Entities**: PascalCase, singular (e.g., `Product`, `PurchaseOrder`)
- **DTOs**: Suffix with purpose (e.g., `ProductDto`, `CreateProductRequest`)
- **Handlers**: `{Entity}{Action}Handler` (e.g., `GetProductQueryHandler`)
- **Endpoints**: Named static methods matching HTTP action (e.g., `GetProduct`, `CreateProduct`)

### Decimal Properties

For financial/precision fields (prices, weights), use `decimal` type in C# and configure precision in EF:

```csharp
builder.Property(p => p.Fiyat).HasPrecision(18, 2);  // Price: 2 decimals
builder.Property(p => p.GR).HasPrecision(18, 3);     // Weight: 3 decimals
```

### String Properties

Always initialize with `= string.Empty;` in entities, or configure as required/optional in EF:

```csharp
builder.Property(p => p.Kod).HasMaxLength(100).IsRequired();
```

### Indexes

Add indexes for foreign keys and frequently queried columns:

```csharp
builder.HasIndex(p => p.Kod);
builder.HasIndex(p => p.ShortCode);
```

## Common Tasks

### Adding a New Entity

1. Create entity in `Domain/{Context}/{Entity}.cs` inheriting from appropriate base class
2. Add `DbSet<Entity>` to `ApplicationDbContext`
3. Create `{Entity}Configuration : IEntityTypeConfiguration<Entity>` in `Infrastructure/Data/Configurations/`
4. Run `dotnet ef migrations add Add{Entity}` and `dotnet ef database update`

### Adding a New Endpoint Group

1. Create class inheriting `EndpointGroupBase` in `Api/Endpoint/{GroupName}.cs`
2. Implement `Map()` method with route definitions
3. Define handler methods (must be named, not lambdas)
4. Send MediatR commands/queries, return Results converted to IResult

### Adding a New Feature (CQRS)

1. **Command/Query**: Create record in `Application/{Feature}/{Action}Command.cs`
2. **Validator**: Create `{Action}CommandValidator : AbstractValidator<{Action}Command>`
3. **Handler**: Implement `IRequestHandler<{Action}Command, Result<T>>`
4. **Mapping**: Register Mapster mapping if needed
5. **Endpoint**: Add handler method to appropriate endpoint group

## Debugging & Logging

- **Serilog**: Configured in `appsettings.json`, logs to `Api/Logs/log-{Date}.txt`
- **Sensitive Data Logging**: Enabled in Development mode (see `DatabaseServiceExtensions.cs`)
- **Performance Warnings**: Automatically logged for requests >500ms

## Testing

(No test projects found - add this section when tests are added)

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

**CRITICAL WORKFLOW**: Before implementing ANY PrimeNG component, you MUST fetch documentation first!

⚠️ **ALWAYS USE `.md` EXTENSION** - Never fetch without it!

| ❌ WRONG                     | ✅ CORRECT                      |
| ---------------------------- | ------------------------------- |
| `https://primeng.org/table`  | `https://primeng.org/table.md`  |
| `https://primeng.org/button` | `https://primeng.org/button.md` |

**Steps:**

1. **Fetch `https://primeng.org/{component}.md`** (NOT `.html`, NOT without extension!)

   - `https://primeng.org/table.md` → p-table
   - `https://primeng.org/skeleton.md` → p-skeleton
   - `https://primeng.org/dialog.md` → p-dialog

2. **Review the fetched markdown** for:

   - Correct import statement
   - Available properties (check for deprecated ones!)
   - Template syntax (`#header`, `#body`, `#footer` etc.)
   - TypeScript example code

3. **For multiple components**: Fetch `https://primeng.org/llms/llms.txt`

**DO NOT** implement a PrimeNG component from memory - ALWAYS fetch the `.md` docs first!

**When to use PrimeNG vs Tailwind:**

- **PrimeNG**: ALL interactive components (buttons, tables, forms, dialogs, menus, inputs)
- **Tailwind**: Layout, spacing, colors, custom containers/cards

**CRITICAL**: Always use PrimeNG components (`p-button`, `p-table`, `p-inputtext`, etc.) instead of native HTML elements for interactive UI.

### API Integration (Type-Safe)

**Generated Client Usage**:

```typescript
import { Component, inject, signal } from "@angular/core";
import { ProductsClient } from "./core/api/api-client";

@Component({
  selector: "app-products",
  imports: [CommonModule], // Import dependencies here, not in module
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

**Error Handling**: `ApiException` class (from NSwag) contains `status`, `message`, `response`.

### Component Conventions

- **Selector Prefix**: `app-` (configured in `angular.json`)
- **File Naming**: `{name}.ts`, `{name}.html`, `{name}.css` (no `.component` suffix in filenames)
- **Signals over Observables**: For component state (unless async pipe needed)

### Key Dependencies

- **PrimeNG 20.3.0**: UI component library (buttons, tables, dialogs)
- **RxJS 7.8**: Reactive programming (Observables, operators)
- **Tailwind CSS 4.1**: Utility-first styling with v4 features

### Angular CLI Commands

```powershell
ng generate component feature/my-component  # Creates standalone component
ng generate service core/services/my-service
ng build  # Production build (outputs to dist/)
```

---

## Cross-Cutting Concerns

### API Contract Synchronization

**Backend-Driven**: Backend OpenAPI spec is the single source of truth.

**Workflow**:

1. Modify backend endpoint/DTO
2. Run backend (`dotnet run` from `backend/Api`)
3. Regenerate client (`npm run nswag` from `angular/`)
4. Angular now has type-safe access to new API

**Base URL Configuration**:

- Backend exposes: `http://localhost:5122`
- Frontend consumes: `API_BASE_URL` token in `app.config.ts`
- NSwag clients inject this token for all HTTP calls

### Error Handling Strategy

**Backend**: Result pattern (no exceptions for business logic)
**Frontend**: RxJS error operators + ApiException type checking

```typescript
this.client.getProduct(id).pipe(
  catchError((err: ApiException) => {
    if (err.status === 404) return of(null);
    throw err;
  })
);
```

---

## Security Considerations (SaaS Requirements)

### Security Mindset

**CRITICAL**: This is a public-facing SaaS application. All code must be written with security as a primary concern.

**Key Principles**:

- **Defense in Depth**: Multiple layers of security, never rely on a single control
- **Least Privilege**: Users and services should have minimum required permissions
- **Input Validation**: Validate and sanitize ALL user inputs on both frontend and backend
- **Tenant Isolation**: Ensure data is strictly isolated between tenants (stores)

### Authentication & Token Security

**Current Implementation**:

- ASP.NET Core Identity with Bearer tokens (MapIdentityApi)
- Access Token: 1 hour, stored in memory (signal)
- Refresh Token: 14 days, stored in localStorage
- Server-side revocation via SecurityStamp

**Security Measures Required**:

- Rate limiting on authentication endpoints (especially /register, /login)
- HTTPS enforced in production
- Secure cookie settings for any future cookie usage

### Multi-Tenant Security

**Current Model (MVP)**:

- User = Tenant (1 user can have multiple stores)
- User.Id is the tenant identifier
- Each Store belongs to a User (StoreOwnerId)

**Future Model**:

- Tenant entity with multiple Users and Stores
- Tenant.Id becomes the isolation key
- Role-based access within tenant (Owner, Manager, Staff)

**Tenant Isolation Rules**:

- Every query MUST filter by tenant identifier (currently User.Id, later Tenant.Id)
- Never trust client-provided tenant ID - derive from authenticated user's claims
- Use query filters in EF Core to automatically apply tenant filtering
- Audit logs should include tenant context

### Input Validation

**Backend**: FluentValidation for all commands/queries
**Frontend**: Angular reactive forms with validation
**Both**: Never trust frontend validation alone - always validate server-side

### Sensitive Data

- Never log sensitive information (passwords, tokens, PII)
- Use structured logging with Serilog (excludes sensitive fields)
- Encrypt sensitive data at rest when required

### Future Security Enhancements

Track security improvements in GitHub Issues:

- [ ] Rate Limiting on auth endpoints (#31)
- [ ] Security audit logging
- [ ] Penetration testing before production launch

---

**Last Updated**: December 2025 | **Target Framework**: .NET 10.0
