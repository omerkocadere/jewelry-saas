# KuyumSmart — Project Reference Guide

**Last Updated**: August 15, 2026

> High-level architectural reference — what exists and why. For deep implementation details see the specialist docs: [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md), [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md), [API-CLIENT.md](API-CLIENT.md), [CACHE-SYSTEM.md](CACHE-SYSTEM.md), [CONCURRENT-SESSION-LIMIT.md](CONCURRENT-SESSION-LIMIT.md), [COOKIE-AUTH-MIGRATION.md](COOKIE-AUTH-MIGRATION.md), [CROSS-TAB-AUTH-SYNC.md](CROSS-TAB-AUTH-SYNC.md), [DASHBOARD-THRESHOLDS.md](DASHBOARD-THRESHOLDS.md), [DESIGN-SYSTEM.md](DESIGN-SYSTEM.md), [EF-GLOBAL-QUERY-FILTER-WARNING.md](EF-GLOBAL-QUERY-FILTER-WARNING.md), [I18N-GUIDE.md](I18N-GUIDE.md), [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md), [IMPERSONATION.md](IMPERSONATION.md), [INVENTORY-SCAN.md](INVENTORY-SCAN.md), [KUYUMSMART-CONTEXT.md](KUYUMSMART-CONTEXT.md), [PRICING-MODES.md](PRICING-MODES.md), [PWA-SETUP.md](PWA-SETUP.md), [SSE-SCALING.md](SSE-SCALING.md), [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md), [TRANSFER-REQUESTS.md](TRANSFER-REQUESTS.md), [ZPL.md](ZPL.md).

---

## Table of Contents

1. [Terminology](#terminology)
2. [Technology Stack](#technology-stack)
3. [Architecture Overview](#architecture-overview)
4. [Domain Layer](#domain-layer)
5. [Application Layer](#application-layer)
6. [Infrastructure Services](#infrastructure-services)
7. [API Endpoints](#api-endpoints)
8. [Frontend](#frontend)
9. [Pricing System](#pricing-system)
10. [Image Management (S3)](#image-management-s3)
11. [Label Generation](#label-generation)
12. [Product Lifecycle & Trash](#product-lifecycle--trash)
13. [Public Product Access](#public-product-access)
14. [Multi-Tenancy & Data Isolation](#multi-tenancy--data-isolation)
15. [Authentication & Security](#authentication--security)
16. [Impersonation](#impersonation)
17. [Caching Strategy](#caching-strategy)
18. [Build & Run](#build--run)
20. [AI Studio](#ai-studio)

---

## Terminology

| Term                  | Meaning                                                           |
| --------------------- | ----------------------------------------------------------------- |
| **Karat**             | Product grade/classification (`8K`, `14K`, `22K`)                 |
| **Purity**            | Domain/API field name storing karat grade (`Product.Purity`)      |
| **Fineness**          | Decimal coefficient used in formulas (`0.333`, `0.585`, `0.916`)  |
| **Fineness Mark (‰)** | Hallmark value in per-mille (`333`, `585`, `916`)                 |
| **PricingMode**       | `GramBased` (metal-weight formula) or `FixedCost` (cost + margin) |
| **ShortCode**         | URL-safe alphanumeric identifier for QR product links             |

---

## Technology Stack

### Backend

| Technology           | Purpose                                                                                                                                                                                                                                           |
| -------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| .NET 10              | Minimal API, Clean Architecture                                                                                                                                                                                                                   |
| EF Core              | SQL Server with soft delete & named query filters                                                                                                                                                                                                 |
| MediatR              | CQRS with 7 pipeline behaviors                                                                                                                                                                                                                    |
| AWSSDK.S3            | Image storage (presigned URLs)                                                                                                                                                                                                                    |
| QRCoder              | QR code PNG generation                                                                                                                                                                                                                            |
| QuestPDF             | Thermal label PDF generation                                                                                                                                                                                                                      |
| Sqids                | Short code encoding/decoding (case-insensitive)                                                                                                                                                                                                   |
| SixLabors.ImageSharp | Image resizing, format conversion, metadata stripping — **Community license expires 2027-08-17** (ID: `ctm_01krt8as09p4p1mzt86132m5xn`; renew at https://licensing.sixlabors.com — upgrade to Commercial if annual gross revenue exceeds $1M USD) |
| Serilog              | Structured logging                                                                                                                                                                                                                                |
| HybridCache          | L1 (memory) + L2 (distributed) caching                                                                                                                                                                                                            |
| Hangfire (SqlServer) | Durable background orchestration for the AI Studio render pipeline + recurring credit-lot expiry sweep; SuperAdmin dashboard at `/hangfire`                                                                                                       |

### Frontend

| Technology      | Purpose                                                                                                              |
| --------------- | ---------------------------------------------------------------------------------------------------------------------- |
| Angular 22      | Standalone, zoneless, signal-based reactivity                                                                        |
| PrimeNG 22      | UI component library (DataTable, Dialog, FileUpload)                                                                 |
| Tailwind CSS v4 | Utility-first styling + `tailwindcss-primeui`                                                                        |
| Transloco v8    | i18n (Turkish, English, German)                                                                                      |
| ApexCharts 6    | Charting behind `ChartCard`. Loaded with a dynamic `import()` so its ~573 kB stays out of the eager bundle — a static import would ride the `@shared/ui` barrel into `app.ts` and download on every page |
| Orval           | Type-safe API client generation from OpenAPI spec — one service + `httpResource` file per tag ([API-CLIENT.md](API-CLIENT.md)) |

### Infrastructure

| Service        | Configuration                                                                                   |
| -------------- | ----------------------------------------------------------------------------------------------- |
| AWS S3         | Image storage (configurable key prefix via `AWS:S3:ImageKeyPrefix`, default: `product-images/`) |
| AWS CloudFront | CDN image delivery (OAC, signed URLs, daily-snap expiry)                                        |
| Health Checks  | `/healthz` (all checks), `/readyz` (ready-tagged)                                               |

---

## Architecture Overview

```
┌──────────┐     ┌──────────────┐     ┌────────────────┐     ┌────────┐
│ Angular  │────▶│  Api Layer   │────▶│ Application    │────▶│ Domain │
│ Frontend │     │ Minimal API  │     │ CQRS Handlers  │     │        │
└──────────┘     └──────┬───────┘     └───────┬────────┘     └────────┘
                        │                     │
                        │              ┌──────┴────────┐
                        └─────────────▶│Infrastructure │
                                       │ EF Core, S3   │
                                       │ Identity, etc. │
                                       └───────────────┘
```

---

## Domain Layer

### Entity Hierarchy

```
BaseEntity<T>                → Id only
  └── BaseAuditableEntity<T> → + Created, CreatedBy, LastModified, LastModifiedBy
        └── FullAuditableEntity<T> → + IsDeleted, DeletedAt, DeletedBy (soft delete)
```

### Core Interfaces

| Interface            | Purpose                                          | Implementers                                                                                                |
| -------------------- | ------------------------------------------------ | ----------------------------------------------------------------------------------------------------------- |
| `IAuditableEntity`   | Created/Modified tracking                        | All auditable entities                                                                                      |
| `ISoftDeletable`     | Soft delete fields                               | Product, Store, Tenant, TransferRequest, ApplicationUser (via `IUser`)                                      |
| `ITenantEntity`      | Multi-tenant isolation (`int TenantId`)          | Product, Store, TenantCategorySetting, Subscription, Payment, InventoryStock, TransferRequest, Notification |
| `IMayBelongToTenant` | Optional tenant binding (`int? TenantId`)        | User (SuperAdmin has null TenantId)                                                                         |
| `IUser`              | Domain-level user contract (avoids Identity dep); extends `ISoftDeletable` so audit trails can still name a deleted account | ApplicationUser |

### Result Pattern

All business operations return `Result` or `Result<T>`. No exceptions for business logic. Errors are defined as `static readonly` in `{Entity}Errors.cs`. `DeveloperMessage` is always in English; user-facing messages live in `AppTranslations.{tr|en|de}.json`.

### Core Entities

**Error types**: `Failure`, `Validation`, `Problem`, `NotFound`, `Conflict`, `Unauthorized`, `Forbidden`, `ServiceUnavailable`, `PaymentRequired` (402 — quota/balance shortfalls like insufficient AI Studio credits; distinct from `Conflict`, which is for resource-state conflicts)

Errors are defined as `static readonly` in `{Entity}Errors.cs`. `DeveloperMessage` is always in English (used as fallback by `ILocalizer`). User-facing localized messages live in `AppTranslations.{tr|en|de}.json` keyed by `Error.Code`.

### Product Entity

`Product` extends `FullAuditableEntity<int>` and implements `ITenantEntity`.

**Core fields**: `Code`, `TenantId`, `StoreId`, `CategoryId`

`Code` is bounded by `ProductCodeRules` (Domain) — **3 to 9 characters**, the single source of truth
for the column width, the write validators and the search-fragment cap alike. Nine is exactly what
the generator produces today: `{3 letters}-{5 digits}` (`YZK-00001`), no slack to spare — and what a
65 mm RFID hang tag can print before the code line reaches the DataMatrix. Rows generated during the
separator-free `YZK00001` interim are eight and fit the same cap.
`angular/src/app/core/constants/product-code.constants.ts` mirrors it by hand — Orval emits types,
not value constants — so change the Domain class first.

**GramBased pricing fields**: `MetalType` (Gold/Silver), `Purity` (Karat enum), `GrossWeight`, `NetWeight`, `Workmanship`

**FixedCost pricing fields**: `FixedCost`, `FixedCostCurrency`, `FixedCostInfo` (value object)

**Shared**: `PricingMode`, `ProfitMargin`, `State`, `IsPublic`, `ShortCode`, `Description`, `TrashedAt`

**Sale snapshot fields** (populated by `MarkAsSoldCommand`): `SoldPrice (decimal?)`, `SoldCurrencyCode (DisplayCurrency, default None)`, `SoldAt (DateTimeOffset?)`, `SoldByUserId (int?)`, `SoldByUserFullName (string?)` — denormalized snapshot of the seller at the time of sale; cleared (reset to `null`/`None`) when reverting back to Active via `MarkAsAvailableCommand`.

**Navigation**: `Tenant`, `Store`, `Category`, `Images` (ICollection\<ProductImage\>)

### ProductState Enum (5 states)

| State      | Value | Description                                   |
| ---------- | ----- | --------------------------------------------- |
| `Draft`    | 0     | Being prepared, not publicly visible          |
| `Active`   | 1     | Available for sale, visible if public         |
| `Archived` | 2     | Intentionally inactive, preserved for records |
| `Deleted`  | 3     | In trash, 30-day retention before hard delete |
| `Sold`     | 4     | Sold to customer, visible with "Sold" badge   |

**Key difference**: `Deleted` sets `TrashedAt` but `IsDeleted` remains false. Only after 30 days or manual permanent delete does `IsDeleted` become true (hiding from query filters).

### ProductImage Entity

`ProductImage` extends `BaseAuditableEntity<int>`.

Fields: `ProductId`, `ImageKey` (S3 object key **prefix**), `DisplayOrder`, `OriginalFileName`

Main image = lowest `DisplayOrder`.

### ProductImageVariant Enum

`Small` · `Medium` · `Large` · `Source` — the set of stored renditions, and the single source of truth for their S3 key suffixes via `Suffix()` (`ImageKey` + suffix = the exact object key). The encode/upload path, the delete sweep, CloudFront signing and the public image endpoint all derive from it. `TryParseServable()` resolves a client-supplied size name (names only, case-insensitive, defaulting to `Medium`) and rejects `Source` — the archival master is never served to a client. Pixel caps live in `ProductImageService`, not here.

### Category Entity

`Category` extends `BaseEntity<int>` (not auditable).

Fields: `Code`, `Name`, `Description`, `DisplayOrder`

Navigation: `Products`, `TenantCategorySettings`

### TenantCategorySetting Entity

`TenantCategorySetting` extends `BaseAuditableEntity<int>`, implements `ITenantEntity`.

Per-tenant category configuration (visibility, ordering). Unique constraint: `TenantId + CategoryId`.

### Karat Enum & KaratFineness Constants

**Gold**: `Karat8` (0.333), `Karat10` (0.417), `Karat14` (0.585), `Karat18` (0.750), `Karat22` (0.916), `Karat24` (0.999)

**Silver**: `Silver800` (0.800), `Silver835` (0.835), `Silver925` (0.925), `Silver999` (0.999)

**Sentinel**: `None` (for FixedCost products)

`KaratFineness` contains only EF LINQ-safe members: `public const decimal` fineness fields and `GoldKarats`/`SilverKarats` FrozenSets. Runtime helpers (`GetFineness()`, `GetFinenessMark()`, `GetDisplayString()`) live in `KaratExtensions` as extension methods on `Karat` — call them after materializing data, never inside EF LINQ expressions.

### Tenant Entity

`Tenant` extends `FullAuditableEntity<int>`.

Fields: `Name` (globally unique), `Description`, `ContactEmail`, `ContactPhone`, `LogoImageKey`, `IsVip (bool)` — when `true`, bypasses subscription **status enforcement in middleware** (access-level gating: Full/ReadOnly/PaymentOnly); numeric limits (`ISubscriptionLimitService`) and module gating (`GetEffectiveModules()`) in command handlers are **not** bypassed; set via `SetTenantVipCommand` (SuperAdmin only).

Navigation: `Users`, `Stores`, `Subscription` (1:1), `Settings` (1:1 → `TenantSettings`)

### TenantSettings Entity

`TenantSettings` extends `BaseAuditableEntity<int>`, implements `ITenantEntity`. **Dedicated 1:1 table** — every tenant has exactly one row. All mutable tenant-level preferences live here (not on `Tenant`).

| Field                   | Type                            | Description                                                                                                                                                                                                          |
| ----------------------- | ------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `AllowPublicProducts`   | `bool` (default true)           | Master switch for public short-code product access                                                                                                                                                                   |
| `PreferredCurrency`     | `DisplayCurrency` (default TRY) | Display currency (prices stored in TRY, shown converted)                                                                                                                                                             |
| `DefaultLabelType`      | `LabelType?`                    | Pre-selected label type for label generation                                                                                                                                                                         |
| `DefaultLabelSheetSize` | `LabelSheetSize?`               | Pre-selected sheet size for label generation                                                                                                                                                                         |
| `LabelZplTemplate`      | `string?`                       | Custom ZPL template for Zebra RFID label printing; supports placeholders `{PRODUCT_CODE}`, `{MEASUREMENT}`, `{MEASUREMENT_LABEL}`, `{KARAT}`, `{WEIGHT}`, `{BRAND}`, `{QR_DATA}`, `{EPC}`, `{PRINT_COUNT}`; falls back to embedded ZD621R template when null |

### Other Domain Entities

| Entity                          | Base Class                          | Purpose                                                                                                                                                                                                                          |
| ------------------------------- | ----------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Store`                         | FullAuditableEntity                 | Jewelry shop/branch within a tenant                                                                                                                                                                                              |
| `ExchangeRate`                  | BaseEntity                          | Currency exchange rate snapshots                                                                                                                                                                                                 |
| `Subscription`                  | BaseAuditableEntity                 | Tenant subscription (status computed)                                                                                                                                                                                            |
| `SubscriptionPeriod`            | BaseAuditableEntity                 | Billing period within a subscription                                                                                                                                                                                             |
| `Payment`                       | BaseAuditableEntity                 | Unified money journal — every tenant cash receipt. `Purpose` (`Subscription` / `CreditPurchase`) discriminates; subscription payments link to a period, AI Studio credit purchases link from `CreditLot.PaymentId` (null period) |
| `InventoryStock`                | BaseAuditableEntity + ITenantEntity | Inventory scan session header (RFID or QR); enforces one-open-per-store via filtered unique index; optional scope frozen as `CategoryId` + `CategoryName` and/or `Purity` (gold karat, static enum — no display string) — null = whole store / all karats; the two scopes are independent (combinable); set on QR (`StartQrScanCommand`) and RFID (`RFID_GetProductSnapshot` `@CategoryId`/`@Purity`)                              |
| `InventoryStockDetail`          | BaseAuditableEntity                 | Scanned product detail row — one per scanned item per session; no direct TenantId (isolation via parent)                                                                                                                         |
| `InventoryStockProductSnapshot` | BaseEntity                          | Point-in-time product state captured at scan-open (Stock rows) and scan-close (Surplus rows); includes denormalized `ImageKey` to avoid join back to `ProductImages` at query time; no direct TenantId                           |
| `InventoryStockParticipant`     | (composite PK entity)               | Tracks per-user scan activity `(InventoryStockId, UserId)`; no direct TenantId (isolation via parent)                                                                                                                            |

> For full InventoryStock / QR scan workflow, entities, SSE events, and endpoints see [INVENTORY-SCAN.md](INVENTORY-SCAN.md).

> Do not add settings columns to `Tenant` itself — all tenant preferences live in `TenantSettings`.

### Product Domain Details

`Product` (`FullAuditableEntity<int>` + `ITenantEntity`) supports two pricing modes (`GramBased`, `FixedCost`), a 5-state lifecycle (`Draft` → `Active` → `Archived` / `Sold`; `Deleted` for trash), optional public visibility via `ShortCode`, and sale snapshots. `Karat` enum covers Gold (8K–24K) and Silver (800–999) grades.

> For pricing mode fields, karat-to-fineness constants, and mode-transition logic see [PRICING-MODES.md](PRICING-MODES.md).

### Transfer Request & Notification Entities

`TransferRequest` (`FullAuditableEntity<int>` + `ITenantEntity`), `TransferRequestItem` (`BaseEntity<int>`), `TransferRequestStatus` enum (Pending / Approved / Rejected / Cancelled).

`Notification` (`BaseAuditableEntity<int>` + `ITenantEntity`), `NotificationType` enum (TransferRequestCreated / Approved / Rejected).

> Full entity fields, workflow, authorization model, SSE delivery, and payload schemas: [TRANSFER-REQUESTS.md](TRANSFER-REQUESTS.md).

---

## Application Layer

### MediatR Pipeline Behaviors (Ordered)

1. **LoggingBehaviour** — Logs request processing start/completion
2. **ValidationBehaviour** — FluentValidation; returns `ValidationError` on failure
3. **TenantValidationBehaviour** — Ensures `ITenantScoped` requests have valid TenantId
4. **ModuleGateBehaviour** — Blocks `IRequiresModule` requests if the tenant's plan lacks the required `TenantModules` flag (reads the cached subscription status, no extra DB hit)
5. **PerformanceBehaviour** — Logs warning if request exceeds 500ms
6. **CachingBehaviour** — Stampede-safe query caching with tenant isolation
7. **CacheInvalidationBehaviour** — Invalidates cache tags after successful commands

Unhandled exceptions are caught by `GlobalExceptionHandler` (`Api/Common/`, ASP.NET Core `IExceptionHandler`), not a MediatR pipeline behavior.

### Cross-Cutting Interfaces

| Interface            | Purpose                                                                 |
| -------------------- | ------------------------------------------------------------------------ |
| `ICacheableQuery`    | Marks queries for caching (provides CacheKey, Tags, Expiration)         |
| `ICacheInvalidating` | Marks commands that invalidate cache tags                               |
| `ITenantScoped`      | Auto-validates tenant context in pipeline                                |
| `IRequiresModule`    | Gates a command/query behind a `TenantModules` flag (`ModuleGateBehaviour`) |

### Multi-Step Atomic Writes

When a handler needs more than one `SaveChanges` to commit as a unit (e.g. an aggregate root plus a dependent
that needs the root's IDENTITY id), use `dbContext.ExecuteInTransactionAsync<T>(...)` from
[`DbContextTransactionExtensions`](../src/backend/Application/Common/Extensions/DbContextTransactionExtensions.cs)
instead of hand-rolling `CreateExecutionStrategy()` + `BeginTransactionAsync`. It wraps the manual transaction in
the SqlServer execution strategy (required since EF rejects a user-initiated transaction that isn't retry-aware),
clears the change tracker before each retry attempt, and commits only when the delegate returns a successful
`Result<T>` — a failure path inside the delegate rolls back via disposal instead of persisting a partial write.
Used by `TenantProvisioningService`, `CreateProductCommand`, `CreateTransferRequestCommand`, `StartQrScanCommand`,
`CreateCreditPurchaseCommand`.

### Tenant Provisioning

`TenantProvisioningService` (`Application/Tenants/Common/`, scoped DI) is the single shared core that creates
**Tenant → TenantSettings → admin user (TenantAdmin role) → first Store → Subscription (trial or paid) →
optional welcome credit** in one transaction, so a tenant never exists without a subscription. Two entry points:

- `RegisterUserCommand` (anonymous self-service) — gated by the `Registration:Enabled` config kill switch
  (**currently `false`**: returns 403 `User.Register.Disabled`; onboarding is sales-led). Always starts a
  Monthly trial on the first active plan. Flip the flag (plus frontend `environment.registrationEnabled`)
  to reopen public sign-up without code changes.
- `CreateTenantCommand` (SuperAdmin, `POST /api/Tenants`) — explicit plan, billing cycle, seat count, and
  trial-or-paid choice.

### Product Handlers

#### Queries

| Handler                   | Returns                            |
| ------------------------- | ---------------------------------- |
| `GetProductsQuery`        | `PaginatedList<ProductSummaryDto>` |
| `GetProductByIdQuery`     | `ProductDto`                       |
| `ScanProductQuery`        | `ProductDto`                       |
| `GetDeletedProductsQuery` | `PaginatedList<DeletedProductDto>` |
| `GetCategoriesQuery`      | `List<CategoryDto>`                |
| `SearchProductsQuery`     | `List<ProductSearchDto>` (capped at 10, uncached — autocomplete for the AI Studio "link to product" picker) |
| `GetProductImageQuery`    | `string` (signed CDN URL for the primary image; anonymous, ShortCode-addressed — see [INVENTORY-SCAN.md](INVENTORY-SCAN.md)) |

#### Commands

| Handler                              | Returns               |
| ------------------------------------ | --------------------- |
| `CreateProductCommand`               | `int`                 |
| `UpdateProductCommand`               | `Result`              |
| `DeleteProductCommand`               | `Result`              |
| `RestoreProductCommand`              | `Result`              |
| `BulkPermanentDeleteProductsCommand` | `BulkDeleteResultDto` |
| `BulkDeleteProductsCommand`          | `BulkDeleteResultDto` |
| `BulkMoveProductsToStoreCommand`     | `BulkMoveResultDto`   |
| `EmptyTrashCommand`                  | `BulkDeleteResultDto` |
| `MarkAsSoldCommand`                  | `Result`              |
| `MarkAsAvailableCommand`             | `Result`              |
| `GenerateProductLabelsCommand`       | `byte[]` (PDF)        |
| `GenerateProductLabelsZplCommand`    | `string` (ZPL)        |

### Product DTOs

| DTO                 | Usage                                |
| ------------------- | ------------------------------------ |
| `ProductBaseDto`    | Abstract base                        |
| `ProductDto`        | Detail view (extends ProductBaseDto) |
| `ProductSummaryDto` | List view (extends ProductBaseDto)   |
| `DeletedProductDto` | Trash view                           |
| `ProductImageDto`   | Image entry                          |
| `ProductSearchDto`  | Autocomplete result (Id/Code/ProductName/ImageCount) |

### Key Application Interfaces

| Interface                   | Location                                                  | Purpose                                                                                      |
| --------------------------- | --------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| `IApplicationDbContext`     | `Common/Interfaces/IApplicationDbContext.cs`              | DbSets, SaveChanges, Transactions                                                            |
| `ICurrentUser`              | `Common/Interfaces/Authentication/ICurrentUser.cs`        | UserId, TenantId, IsSuperAdmin, ImpersonatorId                                               |
| `IUserManager`              | `Common/Interfaces/Authentication/IUserManager.cs`        | User CRUD, role management, sign-in/impersonation                                            |
| `IProductImageService`      | `Common/Interfaces/Services/IProductImageService.cs`      | Upload + delete product images (4 size variants); URLs come from `ICloudFrontSigningService` |
| `IAiStudioAssetService`     | `Common/Interfaces/AiStudio/IAiStudioAssetService.cs`     | Upload/download/delete + signed-URL build for AI Studio assets                               |
| `IShortCodeService`         | `Common/Interfaces/Services/IShortCodeService.cs`         | Sqids encode/decode for `(tenantId, productId)`                                              |
| `IExchangeRateService`      | `Common/Interfaces/Services/IExchangeRateService.cs`      | Metal rates, conversion rates, status                                                        |
| `ICacheService`             | `Common/Interfaces/ICacheService.cs`                      | Get/set/invalidate with tag-based scoping                                                    |
| `IZplLabelRenderer`         | `Common/Interfaces/Services/IZplLabelRenderer.cs`         | Renders ZPL batches for Zebra RFID printers                                                  |
| `ICloudFrontSigningService` | `Common/Interfaces/Services/ICloudFrontSigningService.cs` | Generates signed CloudFront URLs for S3 images                                               |
| `IQrScanEventBus`           | `Common/Interfaces/Services/IQrScanEventBus.cs`           | In-process pub/sub bus for QR scan SSE streams                                               |
| `INotificationService`      | `Common/Interfaces/Services/INotificationService.cs`      | In-process pub/sub bus for per-user notification SSE streams                                 |

### Other Application Handlers

#### User Handlers

| Handler                     | Returns               | Notes                                                                                    |
| --------------------------- | --------------------- | ---------------------------------------------------------------------------------------- |
| `SearchUsersQuery`          | `List<UserSearchDto>` | Autocomplete; max 20 results. Includes deleted accounts flagged `IsDeleted`, ordered last so they cannot crowd live staff out of the 20 |
| `GetUsersByTenantQuery`     | `List<UserProfileDto>` | `IncludeDeleted` (default false) opts into soft-deleted accounts for the "filter by user" pickers; the management grid leaves it off |
| `UpdateUserLanguageCommand` | `Result`              | Sets preferred UI language on user                                                       |
| `RegisterUserCommand`       | `int` (user id)       | Self-service sign-up via `TenantProvisioningService`; disabled while `Registration:Enabled=false` (403) |

#### Tenant Handlers (Admin)

| Handler                            | Returns                    | Auth        |
| ---------------------------------- | -------------------------- | ----------- |
| `GetAllTenantsQuery`               | `PaginatedList<TenantDto>` | SuperAdmin  |
| `SearchTenantsQuery`               | `List<TenantSearchDto>`    | SuperAdmin  |
| `CreateTenantCommand`              | `int` (tenant id)          | SuperAdmin  |
| `SetTenantVipCommand`              | `Result`                   | SuperAdmin  |
| `GetTenantSettingsQuery`           | `TenantSettingsDto`        | Any auth    |
| `UpdateAllowPublicProductsCommand` | `Result`                   | TenantAdmin |

`CreateTenantCommand` provisions the full tenant bundle atomically via `TenantProvisioningService`
(see [Tenant Provisioning](#tenant-provisioning)) and invalidates the `tenants` cache tag.

#### Subscription Handlers

| Handler                        | Returns                 | Auth         |
| ------------------------------ | ----------------------- | ------------ |
| `GetSubscriptionByTenantQuery` | `SubscriptionDetailDto` | TenantAdmin+ |
| `GetUsageQuery`                | `UsageInfoDto`          | TenantAdmin+ |
| `CreateSubscriptionCommand`    | `int`                   | SuperAdmin   |
| `RecordPaymentCommand`         | `int`                   | SuperAdmin   |
| `UpdateSubscriptionCommand`    | `Result`                | SuperAdmin   |
| `ChangeSeatCountCommand`       | `Result`                | SuperAdmin   |
| `CancelSubscriptionCommand`    | `Result`                | SuperAdmin   |
| `UndoCancellationCommand`      | `Result`                | SuperAdmin   |

> Full subscription model: [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md).

#### Subscription Plan Handlers (SuperAdmin only)

| Handler                            | Returns                              |
| ---------------------------------- | ------------------------------------ |
| `GetAllSubscriptionPlansQuery`     | `IReadOnlyList<SubscriptionPlanDto>` |
| `CreateSubscriptionPlanCommand`    | `int`                                |
| `UpdateSubscriptionPlanCommand`    | `Result`                             |
| `SetSubscriptionPlanActiveCommand` | `Result`                             |

#### Admin / Platform Handlers

| Handler                       | Returns                 |
| ----------------------------- | ----------------------- |
| `GetDashboardStatisticsQuery` | `DashboardDto`          |
| `EncodeShortCodeQuery`        | `string`                |
| `DecodeShortCodeQuery`        | `ShortCodeDecodeResult` |

#### InventoryStock Handlers

> Full handler details, SSE events, and workflow: [INVENTORY-SCAN.md](INVENTORY-SCAN.md).

| Handler                         | Returns                                  | Notes                                                                                                                                                                                                                     |
| ------------------------------- | ---------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `GetInventoryStocksQuery`       | `PaginatedList<InventoryStockReportDto>` | Paginated; filters: `StoreId`, `DateOn`, `ScanTypes[]`, `Statuses[]`, `ScannedByUserIds[]`                                                                                                                                |
| `GetInventoryScanReportQuery`   | `InventoryStockReportDto`                | Full report for a single scan session; one runtime aggregation over `InventoryStockProductSnapshots` (`GROUP BY MetalType, Purity, CategoryId` → `ScanBreakdownRow`) rolled up in memory into `purityBreakdowns` (per-MetalType/Karat) and `categoryBreakdowns` (per-CategoryId → `CategoryBreakdownDto`). Single snapshot scan; the two rollups are exact partitions of the same base. Shared by QR and RFID |
| `GetInventoryScanProductsQuery` | `PaginatedList<InventoryProductDto>`     | Scanned products; filters: `InventoryStockId`, `ProductType`, `CategoryName`, `MetalType`, `StoreId`, `State`                                                                                                             |
| `GetQrScanLiveQuery`            | `QrScanLiveDto`                          | Internal snapshot used by SSE handler (`StreamQrScanEvents`) to emit `initial-state` on connect; not exposed as a public REST endpoint                                                                                    |

**Commands** (all `ITenantScoped`): `StartQrScanCommand`, `JoinQrScanCommand`, `RegisterQrScanItemCommand`, `FinalizeQrScanCommand`, `CancelQrScanCommand`.

#### Transfer Request Handlers

`GetTransferRequestsQuery` (not cached — high filter cardinality, real-time operational data), `GetTransferRequestDetailQuery`, `GetTransferRequestExportQuery` (Excel of the transfer's items), `CreateTransferRequestCommand`, `ApproveTransferRequestCommand`, `RejectTransferRequestCommand`, `CancelTransferRequestCommand` (requester-only). Create snapshots each product's gross/net weight onto the item. Approve/Reject enrich the notification payload with store/actor names and skip the notification when the reviewer is the requester.

#### Notification Handlers

`GetNotificationsQuery` (recent, not cached), `MarkNotificationsReadCommand`, `MarkNotificationReadCommand` (single), `DeleteNotificationsCommand` (bell "clear all" — hard delete).

> Full handler details, DTOs, SSE delivery, and cache invalidation rules: [TRANSFER-REQUESTS.md](TRANSFER-REQUESTS.md).

#### Report Handlers

| Handler                | Returns           | Notes                                                                                                                                                                                                                                                                                                                                    |
| ---------------------- | ----------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `GetTenantReportQuery` | `TenantReportDto` | Cacheable (`CacheTags.TenantReport`), `ITenantScoped`; optional `StoreId` filter. Aggregates active products by purity, category, and store, plus **four shelf-age bands**, the **twenty longest-standing products**, and a **sparse daily intake series** (`DailyAdded`, 400 days, grouped on `Created` across every state — a piece taken in during March was still taken in during March even after it sells) (two pages of the ten the client shows at a time). Each grouping carries **two weight bases**: gross (`GrossWeight`, the scale reading) and pure/has (`NetWeight × fineness`). Store distribution is populated only when `StoreId` is null. The three summary counts share one scan (`COUNT(CASE WHEN …)`) and both purity distributions share one `GROUP BY` keyed on metal — don't split them back apart for readability, they were three and two separate passes over the same rows |
| `GetSalesReportQuery` | `SalesReportDto` | Cacheable (`CacheTags.SalesReport`, **15 min**), `ITenantScoped`; optional `StoreId` filter. A 24-month trend and four month × dimension cross-tabs (purity, category, store, seller), plus the daily grain the operational half of the dashboard runs on: a sparse daily series, all-time records, seller × category pulse leaders, and hour-of-day rhythm. Eight `GROUP BY` round trips awaited in sequence (seven when a store filter is set, which skips the store cross-tab) |

Both weight bases cover the same product set — `GramBased`, purity set, metal type matched — so table rows reconcile with their totals. `TotalWeightlessProducts` counts actives outside that set (FixedCost, or missing purity/metal/gross weight) so the gap between product count and weight totals is surfaced rather than silent. Gross totals carry no rounding (a sum of `decimal(9,2)` columns); pure totals round to 3 because the fineness multiplication produces a third decimal.

#### The sales report's four load-bearing decisions

**`SoldAt`, not `State == Sold`.** `DeleteProduct` and `RestoreProduct` move `State` without clearing the sale metadata, so a state filter would erase last March's sale the day someone trashed that product. The predicate seeks `IX_Products_TenantId_SoldAt`, and SQL's `NULL >= x` is `UNKNOWN`, so never-sold rows drop out without a second clause.

**24 buckets, 12 plotted.** Jewelry is seasonal — wedding season, Ramadan, New Year — so month-over-month reads as noise. The older 12 buckets exist solely so every plotted month has the same month a year earlier to sit against. Every scalar total on the DTO covers the **displayed 12 only**, which is what makes the series totals add back up to the headline.

**Sums of days, never averages.** Each cross-tab cell carries `SumDays` (`EF.Functions.DateDiffDay(Created, SoldAt)`, translating to `DATEDIFF(day, …)`); the division happens once at the end, because the mean of per-month means is not the mean. `(SoldAt - Created).TotalDays` does not translate and would drag every sold row into memory.

**No localized text leaves the server.** The response is cached per tenant, not per language, so a server-formatted month name would serve the first caller's language to the whole tenant for 15 minutes. Months travel as raw `{Year, Month}` and categories as `Category.Code`; the client resolves both. `SalesWindow` (internal, unit-tested) owns the bucket calendar, the seller-rename fold, and the top-6-plus-`IsOther` fold.

#### The daily grain

**One query, six features.** A single `GROUP BY` on the sale date feeds the pulse cards and their
period-over-period badges, the card sparklines, the weekly trend, the 365-day calendar and the
all-time records. Each of those as its own request would have been six round trips and six chances
to disagree; as one series it is arithmetic the client does on data already in hand, so switching
period or grain issues nothing.

**The series is sparse; the records are not windowed.** Only days that sold something travel (59
rows for a three-month-old tenant, not 400), and the client zero-fills. The daily query itself is
unbounded — "all-time record" means all time — but only the last `SalesCalendar.DailyDays` reach the
wire; the handler holds the whole history in memory just long enough to pick the records out of it.
Records come back **per metric**, because the day that moved the most pieces is rarely the day that
moved the most gold, and a record whose value is zero comes back null rather than dated.

**`PeriodStarts` travels with the data.** The client cuts the daily series on the same three dates
the leader query was grouped against, so "sold today" and "today's top seller" cannot disagree — the
same reasoning as `RecentSalesDays`. The comparison itself is **period-to-date**: four days into a
week are measured against the first four days of the week before, never against all seven.

**`Hourly` stays UTC.** Everything else on this report buckets on UTC days and is left there, because
a jeweler's trading hours keep the UTC and local calendars aligned — measured over the live data,
every sale falls between 05:00 and 16:00 UTC. The hour-of-day series is the exception where the hour
*is* the information, so the browser shifts it by its own offset; the server still refuses to guess a
timezone the tenant does not have.

**`IX_Products_TenantId_SoldAt` is covering and filtered.** Every aggregation here seeks it and then
wants the same dozen columns; without the `INCLUDE` list the optimizer priced the key lookups above a
full scan and read the whole table instead — 286 logical reads, once per aggregation. Filtered on
`SoldAt IS NOT NULL`, which every consumer's predicate implies, so never-sold rows stay out of an
index no read of theirs can use. Measured on the test database: **286 → 21** reads per aggregation,
and `IX_Products_TenantId_Created` gained the same treatment for the intake series (**286 → 27**).
Together the two indexes cost 88 KB, about 2% of the table's existing index space.

> Verify with `SET STATISTICS IO ON` **and `QUOTED_IDENTIFIER ON`** — a session without it cannot use
> a filtered index at all, silently falls back to the scan, and errors only if you force the index by
> hint. `sqlcmd` needs `-I`; .NET's `SqlClient` sets it by default.

> **`Application.csproj` references `Microsoft.EntityFrameworkCore.SqlServer`** for `EF.Functions.DateDiffDay` — a provider package in the Application layer, on purpose. The layer is already relational-bound and the product is permanently SQL Server; the alternative (`HasDbFunction` + `HasTranslation`) would spread `SqlFunctionExpression`/`SqlFragmentExpression` across two projects, an API Microsoft documents as "typically used by database providers … generally not used in application code". The csproj carries the same note.

#### Stock health

`Product.Created` was read nowhere in the app until the dashboard's stock-health section; with `SoldAt` it answers *how long* stock has been sitting, and neither needed a schema change.

**Shelf-age bands** (0-30 / 31-90 / 91-180 / 181+ days) come back as exactly four zero-filled buckets whose counts sum to `TotalProducts`. Assignment is a `CASE` over precomputed cutoff parameters rather than per-row date arithmetic — no provider-specific date function, and the band grouping keeps `Purity` intact so the fineness multiplication stays in memory like every other weight total on the page. Bounds travel as numbers; the client writes "0-30 gün".

**`CategoryDistributionDto.RecentSaleCount`** is the one figure on this record counted from *sold* rows rather than active ones: units sold in the recent window, per category. It lives here rather than being derived from the sales report because that response folds categories past the top six into one "other" row — and the slow movers a coverage figure exists to surface are exactly the ones that get folded. Client-side, `computeCoverage` turns it into months of cover; the supply table renders those rows and `buildTodoList` picks the urgent ones off the same function, so the two can never disagree.

**`CategoryDistribution` is not a pure stock breakdown**, and that is deliberate. Grouped over active products alone, a category that sold its last piece forms no group and vanishes from the response — which is precisely the row the supply table exists for, since an empty shelf against a live selling rate is *zero* months of cover. Those categories are folded back in from the sales side at `ProductCount = 0`, so the list covers everything that holds stock **or** sold inside the window. The two consumers that read it as a stock breakdown — the category bar chart and the category distribution table — filter to `productCount > 0`; a zero bar and a row of dashes say nothing anyone can act on.

The window that count was measured over rides along as **`TenantReportDto.RecentSalesDays`**, and `computeCoverage` takes it as an argument. It is on the wire because a rate needs both halves: held as a constant on each side instead — 90 days on the server, "three months" on the client — the two drift with nothing to fail. No error, no test, just every months-of-cover figure quietly wrong, and the priority list that ranks on them wrong with it.

**That window is `min(90, days since the tenant's first stocked product)`, not a flat 90.** `MaxRecentSalesDays` is a ceiling; the query takes `MIN(Product.Created)` and clamps. A tenant trading for 73 days divided by three months invents 17 days of no demand, which lands every per-category rate about 20% low and every months-of-cover figure about 25% optimistic — on precisely the young tenants a stock warning is most worth getting right. The anchor is the first *stocked* date rather than the first sale, because the days between stocking and the opening sale are real days of no demand and belong in the denominator.

**`OldestProducts`** carries `Created`, not an age. The response is cached for half an hour, and a day count baked in at cache-write time would be the only stale number on the page.

---

## Infrastructure Services

### ProductImageService (`Infrastructure/Services/Products/`)

Validates images via magic bytes, strips metadata, encodes every `ProductImageVariant` (Q80 for the Small/Medium tiles, Q90 for Large and Source) and uploads to S3 in parallel. Writes/deletes only — display URLs come from `ICloudFrontSigningService`. Shares the decode/validate/encode core (`ImageDecoder`, `WebpEncoding`, `ImageErrors` in `Services/Images/`) with AI Studio's `AiStudioAssetService`, so both pipelines use one Q90 quality standard with no duplicated logic. See [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md).

### ShortCodeService (Singleton)

Sqids-based encode/decode for `(tenantId, productId)` pairs — generates URL-safe short codes for QR product links.

### QRCodeService (Singleton)

QRCoder-based QR PNG generation optimized for small jewelry labels (low error correction for larger, bolder squares).

### ThermalLabelService

QuestPDF-based PDF label generation in Flag (94×14mm) and Rfid (65×28mm) formats with optional sheet sizes. Each label carries the store name, the product code with the measurement trailing it, and — for GramBased products — karat and gross weight. See [ZPL.md](ZPL.md) for ZPL/Zebra RFID printing.

### ExchangeRateService (Scoped)

Request-scoped metal rate snapshot (gold/silver + currency pairs) with anomaly detection and dual-provider fallback.

### CacheService (HybridCache)

L1 in-memory (10 min) + L2 distributed (30 min) with tag-based invalidation and automatic tenant-scoped key prefixing. See [CACHE-SYSTEM.md](CACHE-SYSTEM.md).

### QrScanEventBus (Singleton)

In-process pub/sub bus for QR inventory scan SSE streams, swappable with Redis Pub/Sub. See [SSE-SCALING.md](SSE-SCALING.md).

### ZPL Label Renderer

`IZplLabelRenderer` — renders ZPL batches for Zebra RFID printers using the tenant's configured template or the embedded ZD621R fallback. See [ZPL.md](ZPL.md).

### OpenTelemetry / Telemetry

`BusinessMetricsService` — background service that publishes active tenant count and subscription status gauges every 180 s.

### QrScanAutoCancelService

Background sweep (every 10 min) that auto-cancels QR scan sessions idle longer than 1 hour.

### NotificationEventBus (Singleton)

In-process per-user SSE channel bus for real-time notification delivery. See [TRANSFER-REQUESTS.md](TRANSFER-REQUESTS.md) and [SSE-SCALING.md](SSE-SCALING.md).

### CachedSubscriptionStatusService

Per-tenant computed subscription status cache. Invalidated on VIP flag or subscription data changes.

### Configuration

**AwsOptions** (bound from `appsettings.json` → `"AWS"` section):

```json
{
  "AWS": {
    "Region": "eu-central-1",
    "S3": {
      "BucketName": "kuyumsmart",
      "PresignedUrlExpirationMinutes": 60
    }
  }
}
```

> AWS credentials are resolved via the default credential chain — not stored in appsettings.

---

## API Endpoints

### Products (`/api/products`)

| Method | Route                 | Auth                      | Returns                            |
| ------ | --------------------- | ------------------------- | ---------------------------------- |
| GET    | `/scan/{code}`        | Anonymous / Auth          | `ProductDto`                       |
| GET    | `/image/{shortCode}`  | Anonymous                 | 302 → signed CDN URL               |
| GET    | `/`                   | Required                  | `PaginatedList<ProductSummaryDto>` |
| GET    | `/{id}`               | Required                  | `ProductDto`                       |
| POST   | `/`                   | TenantAdmin               | `int` (Created)                    |
| PUT    | `/{id}`               | TenantAdmin               | 204 No Content                     |
| DELETE | `/{id}`               | TenantAdmin               | 204 No Content                     |
| GET    | `/trash`              | Required                  | `PaginatedList<DeletedProductDto>` |
| POST   | `/trash/{id}/restore` | TenantAdmin or SuperAdmin | 204 No Content                     |
| DELETE | `/trash/{id}`         | TenantAdmin or SuperAdmin | 204 No Content                     |
| POST   | `/trash/bulk-delete`  | TenantAdmin or SuperAdmin | `BulkDeleteResultDto`              |
| POST   | `/trash/empty`        | TenantAdmin or SuperAdmin | `BulkDeleteResultDto`              |
| GET    | `/categories`         | Required                  | `List<CategoryDto>`                |
| GET    | `/search`             | Required                  | `List<ProductSearchDto>`           |
| POST   | `/labels`             | TenantAdmin               | `byte[]` (PDF)                     |
| POST   | `/labels/zpl`         | TenantAdmin               | `string` (ZPL)                     |
| POST   | `/bulk/soft-delete`   | TenantAdmin               | `BulkDeleteResultDto`              |
| POST   | `/bulk/move-to-store` | TenantAdmin               | `BulkMoveResultDto`                |
| PATCH  | `/{id}/sold`          | TenantAdmin               | 204 No Content                     |
| PATCH  | `/{id}/available`     | TenantAdmin               | 204 No Content                     |

### Other Endpoint Groups

| Group                      | Prefix                        | Key Endpoints                                                                                                                     |
| -------------------------- | ----------------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| **Stores**                 | `/api/stores`                 | CRUD (list, create, update, delete)                                                                                               |
| **Users**                  | `/api/users`                  | Register (403 while `Registration:Enabled=false`), login, profile, update, `GET /search`, `PATCH /language`; admin CRUD; SuperAdmin user list |
| **Subscriptions**          | `/api/subscriptions`          | Create, record payment, update, change seats, cancel, undo — see [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md) |
| **SubscriptionPlans**      | `/api/SubscriptionPlans`      | List, create, update, set-active (SuperAdmin)                                                                                     |
| **ExchangeRates**          | `/api/exchangerates`          | Rate status with provider validation                                                                                              |
| **Reports**                | `/api/Reports`                | `GET /` — inventory: product counts plus both weight bases per purity/category/store, gross (tartı, scale reading) and pure (has, `NetWeight × fineness`). `GET /sales` — 24-month sales trend plus month × purity/category/store/seller cross-tabs. Both TenantAdminOrSuperAdmin, both take an optional `StoreId` |
| **TenantCategorySettings** | `/api/tenantcategorysettings` | Get/update/remove per-tenant categories                                                                                           |
| **Settings**               | `/api/settings`               | Get all settings; update currency, public products, label defaults (TenantAdmin)                                                  |
| **Admin/Dashboard**        | `/api/Dashboard`              | SuperAdmin aggregated stats                                                                                                       |
| **Admin/Tenants**          | `/api/Tenants`                | List, search, **create (atomic tenant provisioning)**, update, delete, set VIP (SuperAdmin)                                       |
| **Admin/CacheManagement**  | `/api/CacheManagement`        | List tags, clear all, clear by tag (SuperAdmin)                                                                                   |
| **Admin/Impersonation**    | `/api/Impersonation`          | Impersonate/exit (SuperAdmin) — see [IMPERSONATION.md](IMPERSONATION.md)                                                          |
| **Admin/ShortCodes**       | `/api/ShortCodes`             | Encode/decode utilities (SuperAdmin)                                                                                              |
| **InventoryStocks**        | `/api/inventorystocks`        | RFID and QR inventory scan sessions — see [INVENTORY-SCAN.md](INVENTORY-SCAN.md)                                                  |
| **TransferRequests**       | `/api/TransferRequests`       | Create, list, detail, export (Excel), approve, reject, cancel — TenantAdmin or StockOfficer                                       |
| **Notifications**          | `/api/Notifications`          | List, mark-all-read, mark-one-read, delete-all, SSE stream — see [TRANSFER-REQUESTS.md](TRANSFER-REQUESTS.md)                     |
| **Identity**               | `/api/users/identity/*`       | Login, refresh, register, password reset (ASP.NET Core Identity, subgroup of Users)                                               |

### Endpoint Conventions

- All endpoint groups extend `EndpointGroupBase` and are auto-discovered via `MapEndpoints()`
- **Named static methods** required (no lambdas) — generates OpenAPI operation names
- `[FromForm]` endpoints disable antiforgery (CSRF protected via `SameSite` + CORS)
- `Result.Match(Results.Ok, CustomResults.Problem)` pattern for consistent error responses

---

## Frontend

### Directory Structure

```
src/angular/src/app/
├── core/
│   ├── api/            → generated API client (DO NOT edit manually) — one folder per tag:
│   │                     {tag}.service.ts (HttpClient, all verbs) + models/
│   ├── auth/           → AuthManager, ImpersonationManager, guards, cross-tab channel
│   ├── interceptors/   → apiBaseUrl, credentials, language, auth, subscriptionStatus, error (in that order)
│   ├── state/          → SessionStore, SubscriptionStore, NavigationStore, TransferAlertsStore
│   ├── ui/             → TableState + [appTableState], InfiniteScroll directive, Toast/ConfirmDialog/GlobalDialog/FileDownload helpers
│   ├── i18n/           → LanguageManager, injectT, interceptor, PrimeNG locales, Transloco loader/title strategy
│   ├── theme/          → ThemeManager, KuyumSmart PrimeNG preset
│   ├── layout/         → AppShell, menu items, NotificationBell, UserAvatarMenu
│   ├── services/       → NotificationManager (SSE push)
│   ├── hardware/       → Barcode scanner, Zebra printing
│   ├── media/          → CameraManager, camera scanner
│   ├── constants/      → API endpoints, app roles, error codes, alert severities + appearance table,
│   │                     role display table (label key + tag severity, precedence order)
│   ├── utils/          → form.utils (isFilterValueActive), local-storage, media-query signal,
│   │                     navigation reset, modal history, view transition, url, SSE, relative-time
│   └── data/           → LookupData (categories, karats, stores)
├── features/
│   ├── products/       → ProductList, ProductFormDialog, ProductDetail, ProductTrash, ProductMoveDialog, MarkAsSoldDialog, Kiosk
│   ├── transfers/      → TransferList, TransferDetailDialog (transfer-role.guard)
│   ├── inventory/      → InventoryScanList, InventoryScanReport, QrScanStart, QrScan
│   ├── ai-studio/      → Composer, Library, DirectionPicker, DownloadMenu (see AI-STUDIO-SYSTEM.md)
│   ├── stores/         → Store management
│   ├── auth/           → Login, Register
│   ├── admin/          → UserManagement, Subscription, TenantCategorySettings, TenantSettings
│   ├── dashboard/      → TenantDashboard (+ TodoStrip, PulseStrip, SalesPanel, RankingTable,
│   │                     StockAgePanel, SupplyTable, PurityTable, DistributionTable, and the shared
│   │                     SelectorField/CardGrid) over six pure modules — stock-coverage.ts,
│   │                     stock-action.ts, todo-items.ts, pulse-metrics.ts, stock-shares.ts and
│   │                     sales-calendar.ts — which own every threshold, every date rule and the
│   │                     inventory-to-sales join, and are unit-tested; the components hold none of
│   │                     their own. sales-calendar.ts is the bottom layer and knows no locale:
│   │                     RankingMetric, Totals and the day arithmetic live there, while everything
│   │                     that turns a reading into words (units, seller and category names) is
│   │                     dashboard-format.ts one layer up.
│   │                     TodoStrip is the first card on the page and answers "is there anything I
│   │                     need to do right now": buildTodoList() collects what is running out, what
│   │                     is sitting and whether sales are slowing, ranks everything by months of
│   │                     cover, and groups it by urgency — each row scrolling to the card that
│   │                     explains it. Nothing is truncated: the card starts collapsed with its count
│   │                     in the header, so the glance costs one line whatever the length. It
│   │                     replaced AlertStrip/alert-rules.ts, which counted ("4 categories running
│   │                     low") where this names, and it reads computeCoverage() so a figure here can
│   │                     never disagree with SupplyTable.
│   │                     PulseStrip is the operational half: today / this week / this month, each
│   │                     against the same span of the period before it, plus that period's top
│   │                     seller and top category, and two tiles carrying the shop's current selling
│   │                     rate. That rate is always measured over a fixed 30 days against the 30
│   │                     before — the period selector re-expresses it per day, week or month but
│   │                     never narrows the window, so the badge is unchanged across all three. It
│   │                     renders *above* the twelve-month section's MIN_SALES gate (stock-action.ts,
│   │                     the same constant the Durum verdict uses), so a tenant in its first
│   │                     fortnight sees something true. Its arithmetic — baselines, the
│   │                     elapsed-share scaling and the leader tie-break — lives in pulse-metrics.ts.
│   │                     RankingTable carries both shares — of sales over the last 12 months and
│   │                     of the stock standing in the case today, in whichever metric is selected —
│   │                     plus a Durum verdict from stock-action.ts (undersupplied / balanced /
│   │                     oversupplied) with the figures and the reasoning behind it. SupplyTable
│   │                     still answers the timing question (months of cover); this one answers mix.
│   ├── platform/       → TenantManagement, PlatformUsers, Cache, ShortCodes, Dashboard, AiStudioDirections
│   ├── user-profile/   → Profile settings
│   ├── landing/        → Public marketing page
│   └── home/           → role branch: TenantDashboard (deferred) or the quick-access tiles
└── shared/
    ├── ui/             → PageHeader, DialogHeader, CardHeader, FilterPanel, StatCard, SummaryCard,
    │                     ChartCard, AlertDialog, FlagSelect, ImagePreview, DecorativeLine,
    │                     WhatsappButton, UserName (a person's name + a pi-trash marker when the
    │                     account is deleted)
    │                     — the one folder for reusable components, barrel at index.ts
    │                     CardHeader is the title/subtitle block inside a p-card's #header, shared
    │                     by ChartCard and the four dashboard tables so the heading cannot drift.
    │                     ChartCard config is a union: SingleSeriesConfig (label/value pairs,
    │                     line|bar|donut) or MultiSeriesConfig (named series over shared
    │                     categories, line|bar, plus labelSeries / tall / zoomable). Only the
    │                     union and the point type are exported; the two members are internal.
    │                     ChartCard patches the live chart with updateOptions and rebuilds only
    │                     when the chart type changes — the wrappers' own behaviour.
    │                     SummaryCard's badge takes kind: 'count' (always an up arrow) or 'delta'
    │                     (signed, arrow follows the sign). ApexCharts stays behind a dynamic
    │                     import() inside ChartCard; the zoom toolbar is a second, lazier import
    │                     that only a zoomable config pays for.
    ├── forms/          → SIGNAL_FORM bundle, submitToApi (Signal Forms → API errors), validators,
    │                     ValidationMessage — every form is on Signal Forms; no FormGroup remains
    ├── pipes/          → AppCurrencyPipe, GramPipe (locale-aware gram formatting)
    ├── utils/          → date-range helpers, image compression, phone helpers
    ├── types/          → LabeledOption/FlagOption
    └── constants/      → Currency constants
```

> **What is *not* here.** A component with a single consuming feature lives in that feature, not in
> `shared/` — `ExchangeRateBar` and `ExpandPanel` under `product-list/`, `Turnstile` under
> `register/`, the three autocompletes under `features/products/`. `.claude/rules/frontend.md` carries
> the rule and why the old second components folder was removed.

### Key Patterns

| Pattern                 | Implementation                                                                             |
| ----------------------- | -------------------------------------------------------------------------------------------- |
| Standalone components   | No NgModules                                                                               |
| Signal-based reactivity | `signal()`, `computed()`, `linkedSignal()`, `debounced()`                                  |
| Functional DI           | `inject()` over constructor injection                                                      |
| Template separation     | `templateUrl: './component.html'`                                                          |
| Reactive reads          | `rxResource({ params, stream })` over the generated service method; `params` → `undefined` fetches nothing |
| Commands (writes)       | Generated service method + `await lastValueFrom(...)` — `resource` is read-only            |
| Lazy tables             | `TableState<TDto>` provided per component (never hand-rolled paging/sorting/debounce)       |
| Translation             | `injectT()` → `t('key')` in templates                                                      |

> For i18n setup, language detection, `injectT()` internals, and backend localization pipeline, see [I18N-GUIDE.md](I18N-GUIDE.md).

> For design tokens, component patterns, page layout, error/empty state standards, and styling conventions, see [DESIGN-SYSTEM.md](DESIGN-SYSTEM.md).

> For cross-tab authentication sync (`BroadcastChannel` API, login/logout/impersonation propagation), see [CROSS-TAB-AUTH-SYNC.md](CROSS-TAB-AUTH-SYNC.md).

> For PWA setup (manifest-only approach, icon set, why Service Worker is not used), see [PWA-SETUP.md](PWA-SETUP.md).

### Routes

```
/                    → redirect to /home
/login               → [guestGuard] Login
/register            → [registrationEnabled flag + guestGuard] Register (never matches while environment.registrationEnabled=false)
/landing             → Public landing page
/product/:shortCode  → ProductDetail (public QR view)
/p/:shortCode        → redirect to /product/:shortCode
/kiosk               → [authGuard] KioskComponent (no AppShell)

[authGuard] AppShell:
  /home              → Home — a role branch, not a page. A TenantAdmin gets TenantDashboard
                       behind a single @defer (its chunk never reaches a StoreStaff cold load);
                       everyone else gets the quick-access tiles derived from the sidebar menu.
                       There is no separate "reports" page and no separate landing page.
  /profile           → UserProfile
  /payment           → SubscriptionPayment
  /products          → ProductList
  /products/trash    → ProductTrash
  /inventory         → InventoryScanList (RFID + QR scan history)
  /inventory/:id     → InventoryScanReport
  /inventory/qr-scan-start → QrScanStart
  /inventory/qr-scan/:id   → QrScan (live scanning with SSE push)
  /transfers               → TransferList [transferRoleGuard — TenantAdmin or StockOfficer]

  [adminGuard] /admin/...            (empty path redirects to stores)
    /stores                   → StoreList
    /reports                  → redirect to /home (kept so old bookmarks land somewhere real)
    /tenant-category-settings → TenantCategorySettings
    /subscription             → SubscriptionView
    /users                    → UserManagement
    /settings                 → TenantSettings

  [superAdminGuard] /platform/...    (empty path redirects to dashboard)
    /dashboard            → Dashboard
    /tenants              → TenantManagement
    /shortcode-utility    → ShortCodeUtility
    /cache                → CacheManagement
    /users                → PlatformUserManagement
    /subscription-plans   → SubscriptionPlans
    /ai-studio-directions → AiStudioDirections (creative direction catalog: thumbnails + activation)
    /ai-studio-stats      → AiStudioStats
```

### State Management

| Store               | Scope     | Key Fields                                                                                                                                                                                                                                                                                 |
| ------------------- | --------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `SessionStore`      | Global    | User profile, roles, isImpersonating, isAuthenticated; computed helpers: `isTenantAdmin()`, `isStockOfficer()`, `canManageStore()`                                                                                                                                                         |
| `SubscriptionStore` | Global    | Status, accessLevel (Full/ReadOnly/PaymentOnly), daysRemaining                                                                                                                                                                                                                             |
| `NavigationStore`   | Global    | Mobile/desktop breakpoint and the persisted compact mode. The sidebar rail and mobile drawer are AppShell's own signals — root-scoped view state outlived the shell it belonged to                                                                                                                                                                                                                              |
| `TransferAlertsStore` | Global  | Pending inter-store transfer counts driving the nav badge                                                                                                                                                                                                                                  |
| `TableState<T>`     | Per-table | Paging, sorting, debounced filtering and selection for a lazy `p-table`. One `connectSource({ criteria, params, fetch })` call wires it to any generated service method; `params` runs in a reactive computed (signals read there are tracked) and returning `undefined` fetches nothing. Also exposes `linkedSignal` accumulation (`accumulatedItems`/`hasMore`/`loadMore`) for infinite-scroll grids via `[appInfiniteScroll]`. Full contract on the class in `src/angular/src/app/core/ui/table.state.ts` |

### API Integration

Backend OpenAPI spec is the source of truth. **Orval** generates one folder per endpoint tag —
`{tag}.service.ts` (`HttpClient`, all verbs) — plus one `models/` file per DTO, enum and `*Params`
type. Params are a single PascalCase object; annotate it with its `Get*Params` type so a renamed
backend field becomes a compile error. No `httpResource` wrappers are emitted.

```powershell
# Terminal 1 — keep running
cd src/backend/Api && dotnet run

# Terminal 2 — regenerate client
cd src/angular && npm run api
```

> **Never edit anything under** `src/angular/src/app/core/api/` — it is regenerated.

> For Orval configuration, generated shapes, base-URL handling, and the reads-vs-commands rule, see [API-CLIENT.md](API-CLIENT.md). Orval is the only client — the retired NSwag output (`api-client.ts`) was deleted with its last call sites.

---

## Pricing System

> Full reference: [PRICING-MODES.md](PRICING-MODES.md)

Two pricing modes: `GramBased` (metal weight × fineness × rate × margin) and `FixedCost` (cost × conversion × margin). `GetProductsQuery` builds SQL-side price sort expressions before pagination. `ScanProductQuery` strips pricing internals for non-owner callers.

---

## Image Management (S3)

Upload pipeline: magic-byte validation → AutoOrient → metadata strip → four WebP variants
(`ProductImageVariant`) → parallel S3 upload, served through CloudFront. The decode/encode core in
`Infrastructure/Services/Images/` is shared by `ProductImageService` and AI Studio's
`AiStudioAssetService`, so there is one source standard, not two. The frontend pre-compresses before
upload and renders through `NgOptimizedImage`, binding one fixed variant per surface.

Failed S3 deletes are **accepted, not reclaimed** — they cost storage but risk no integrity, and are
counted at the choke point via the `StorageDeletionsFailed` counter for alerting.

> Pipeline detail, variant sizes and quality, the S3 key pattern, CloudFront signing, orphan
> handling, frontend rendering and configuration: [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md).

## Label Generation

> For ZPL / Zebra RFID printing details, templates, and EPC format, see [ZPL.md](ZPL.md).

PDF labels via `POST /api/products/labels` — QuestPDF, Flag (94×14mm) or Rfid (65×28mm) format, optional sheet sizes (A4/A5/Letter). ZPL labels via `POST /api/products/labels/zpl` — Zebra direct print using tenant-configured or default ZD621R template.

**Printed fields:** store name, product code, and the product's measurement (ring size, chain length…) trailing the code on the same line — omitted when the category defines none, which `Product.MeasurementValue` already encodes as null, so no label path loads the category. GramBased products also print karat and gross weight; FixedCost products do not store either and omit that line. No pricing information ever reaches a label.

---

## Product Lifecycle & Trash

```
Draft → Active → Sold (reversible → Active)
  ↓                ↓
  ↓            Archived (preserved for records)
  ↓
Deleted (trash, 30-day retention)
  ↓
IsDeleted=true (permanent, S3 images cleaned)
```

- **Delete**: `State=Deleted`, `TrashedAt=now` — `IsDeleted` stays false
- **Restore**: Within 30 days → `State=Draft`, `TrashedAt` cleared
- **Permanent delete**: Hard delete + best-effort S3 image cleanup via `IProductImageService.DeleteProductImagesAsync`
- DB transaction commits first, S3 deletion after — ensures data consistency on failure

---

## Public Product Access

`GET /api/products/scan/{code}` accepts a **ShortCode** (Sqids-encoded QR link) or a **CustomBarcode**. ShortCode path uses `IgnoreQueryFilters(["TenantFilter"])` for cross-tenant access; CustomBarcode requires authentication.

A product is publicly visible to anonymous visitors when `Product.IsPublic == true`, `TenantSettings.AllowPublicProducts == true`, and `Product.State` is Active or Sold. Owners and SuperAdmin always have access with optional `AccessWarnings`.

---

## Multi-Tenancy & Data Isolation

Two named EF Core query filters auto-applied to all queries:

```
SoftDelete:    WHERE IsDeleted = false
TenantFilter:  WHERE (CurrentTenantId IS NULL) OR (TenantId = CurrentTenantId)
```

**SuperAdmin bypass**: Null `TenantId` disables TenantFilter; SoftDelete always remains active.

| Interceptor                  | Purpose                                            |
| ---------------------------- | -------------------------------------------------- |
| `AuditableEntityInterceptor` | Auto-sets Created/Modified timestamps and user IDs |
| `SoftDeleteInterceptor`      | Converts deletes to soft deletes                   |
| `TenantEntityInterceptor`    | Auto-sets `TenantId` on insert from CurrentUser    |

> **Security note**: SuperAdmin mutation endpoints that rely solely on TenantFilter will operate across all tenants — handlers must explicitly guard with a TenantId check when needed.

### Naming a deleted user

`ApplicationUser` is soft-deleted, so `dbContext.Users` hides a departed colleague — and with them every
audit name, participant tag and seller row that resolved through it. Names are data the history needs, so
they are still reported, paired with an `IsDeleted` flag the client marks.

`Application/Common/UserNames/UserNameExtensions.cs` is the **only** place allowed to lift that filter:

| Member                | Purpose                                                                         |
| --------------------- | -------------------------------------------------------------------------------- |
| `ToUserRef`           | The display-name rule as an EF-translatable expression: full name → login → e-mail |
| `Format(...)`         | The same rule for claims already in memory (SSE payloads)                        |
| `ResolveAsync(ids)`   | One standalone `Users.WithDeleted()` query → `UserNameLookup`                    |
| `DeletedIdsAsync(ids)` | Only *which* IDs are deleted — for surfaces whose label is a snapshot            |
| `UserNameLookup`      | `NameOf` / `IsDeleted` / `Enrich<T>` over `IAuditUserNames`                      |

`Enrich<T>` also fills the seller's deleted flag on any DTO that declares **`ISellerUserName`** —
`ProductBaseDto` and the export row do. Only the flag: `SoldByUserFullName` is the name as snapshotted
at sale time, and overwriting it with the account's present name would rewrite what the receipt said.
The pairing lives on the DTO rather than as a loop in each handler because three of them had written
that loop by hand, and the fourth would have been the one that forgot — a missing icon, nothing failing.

**Why two steps rather than a JOIN.** `IgnoreQueryFilters` is a *query-level* flag, not a per-subquery
one. Lifting `SoftDelete` inside a list query would also lift it off the soft-deletable `Product` or
`TransferRequest` being paged — leaking trashed rows to fix a missing name. So every surface pages first,
then resolves names against `Users` alone. The `TenantFilter` deliberately stays on: soft delete does not
clear `TenantId`, so a tenant sees its own leavers and nobody else's.

**Absence is not deletion.** An ID that resolves to nothing (hard-deleted, another tenant) yields a null
name and `IsDeleted = false`, so the client renders a dash rather than an unexplained trash icon.

Surfaces on this path: product list / trash / export / detail, transfer list + detail, all four inventory
scan queries, and the sales report's seller ranking. `Product.SoldByUserFullName` is the one label that was
already immune — a snapshot written at sale time — so only its flag is resolved, never its text.

---

## Authentication & Security

> Full reference: [COOKIE-AUTH-MIGRATION.md](COOKIE-AUTH-MIGRATION.md)

HttpOnly cookie-based auth (ASP.NET Core Identity, `?useCookies=true`). Cookie `.KuyumSmart.Auth` has a 7-day sliding expiration. SecurityStamp revalidated every 5 min — password and role changes propagate quickly.

| Policy                          | Required Role             |
| ------------------------------- | ------------------------- |
| `SuperAdminPolicy`              | SuperAdmin                |
| `TenantAdminPolicy`             | TenantAdmin               |
| `TenantAdminOrSuperAdminPolicy` | TenantAdmin or SuperAdmin |

CSRF mitigated via `SameSite=Lax` cookies + CORS origin validation.

### Rate Limiting

Configured in `Api/Extensions/SecurityExtensions.cs` (`AddSecurity` / `UseSecurity`). No queuing anywhere — excess requests fail fast with **429** carrying a localized `ProblemDetails` body (`code` = `RateLimit.TooManyRequests`) and a `Retry-After` header. `UseAuthentication()` runs **before** `UseRateLimiter()` so authenticated traffic can be partitioned by user/tenant claims; per-IP keys use the real client IP resolved upstream by `UseProxyHeaders`.

A **global** sliding-window limiter applies to every endpoint (300 req/min, partitioned per authenticated user, else per IP) as a volumetric/DoS backstop. Named per-endpoint policies chain on top (both must pass):

| Policy constant                | Name             | Applied to                                    | Limit / key                     |
| ------------------------------ | ---------------- | --------------------------------------------- | ------------------------------- |
| `LoginRateLimitPolicy`         | `login`          | Custom login endpoint                         | 10 / min · per IP               |
| `RegisterRateLimitPolicy`      | `register`       | Anonymous self-service registration (endpoint currently returns 403 — `Registration:Enabled=false`) | 5 / hour · per IP |
| `PublicScanRateLimitPolicy`    | `public-scan`    | Public `/scan/{code}` lookup (anonymous)      | 30 / min · per IP               |
| `PublicImageRateLimitPolicy`   | `public-image`   | Public `/image/{shortCode}` redirect used by the RFID handheld (anonymous) | 240 / min · per IP |
| `AiGenerationRateLimitPolicy`  | `ai-generation`  | AI Studio job-creation endpoints              | 15 / min · per **tenant**       |
| `SensitiveEmailRateLimitPolicy`| `sensitive-email`| Identity `forgotPassword` / `resendConfirmationEmail` (path-aware — rest of the Identity group pass a no-op limiter) | 5 / 15 min · per IP |

**Client IP behind a proxy** (`ForwardedHeadersExtensions.UseProxyHeaders` + `ProxyHeadersOptions`, section `"ForwardedHeaders"`): the per-IP limiters above are only as trustworthy as `RemoteIpAddress`. `X-Forwarded-For` is caller-supplied text, so the forwarded-headers middleware is **skipped entirely** unless `KnownProxies` / `KnownNetworks` is populated — with an empty allowlist it would trust the header from anyone, letting a caller forge a new IP per request and reset every IP-partitioned limiter. Entries are bound and validated at startup through the standard `AddValidatedOptions` pipeline (`IValidatableObject` reports *every* malformed IP/CIDR at once), and `ForwardLimit = 1` reads only the rightmost hop. The allowlist alone is not sufficient — direct network access to the origin must also be blocked.

---

## Impersonation

> Full reference: [IMPERSONATION.md](IMPERSONATION.md)

SuperAdmin can temporarily authenticate as any tenant user. `POST /api/Impersonation/{userId}` sets the impersonated user's auth cookie with an `impersonator_id` claim. Exit via `POST /api/Impersonation/exit`.

---

## Caching Strategy

> Full reference: [CACHE-SYSTEM.md](CACHE-SYSTEM.md)

HybridCache with L1 (in-memory, 10 min) + L2 (distributed, 30 min). `ICacheableQuery` → cached by `CachingBehaviour`; `ICacheInvalidating` → tag-based invalidation on success. Tenant-scoped cache keys are automatically prefixed `"t:{tenantId}:"`.

---

## Build & Run

```powershell
.\StartKuyumSmart.ps1        # Full stack (Angular + .NET + Cloudflare Tunnel)
# Or individually:
cd src/backend/Api && dotnet run  # http://localhost:5122
cd src/angular && npm start       # http://localhost:4201
```

### Database Migrations

From the **repo root** (`src/`):

```bash
dotnet ef migrations add {Name} --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
```

### Secrets (`.env`)

Secrets are read from **`src/backend/Api/.env`** (loaded by DotNetEnv at startup; git-ignored; real OS/CI env vars override it). Edit that file — see it for the full key list. Nested config keys use `__`:

```bash
# src/backend/Api/.env  (example keys — values redacted)
ConnectionStrings__ProdConnection=...
SuperAdmin__Email=...
SuperAdmin__Password=...
AWS__CloudFront__PrivateKeyPem=...
AiStudio__FalAi__ApiKey=...
```

### API Client Regeneration

Run in **separate terminals** — the generator in the same terminal as `dotnet run` kills the backend.

```powershell
# Terminal 1
cd src/backend/Api && dotnet run

# Terminal 2
cd src/angular && npm run api
```

### Request Pipeline

```
HTTPS Redirection → CORS → Static Files → Authentication → Rate Limiter → Subscription Middleware → Authorization → Endpoint Mapping → Fallback (index.html)
```

---

## AI Studio

Turns a single product photo into creative-direction-driven premium variations, sold through a
prepaid credit wallet. Self-contained subsystem.

**Access needs both axes**: the `TenantModules.AiStudio` plan flag (enforced by `IRequiresModule` +
`ModuleGateBehaviour`, see Application Layer above) *and* a positive credit balance. Module missing →
403; no credit → 402.

**Domain** (`Domain/AiStudio/`): `CreditPackage`, `CreditLot`, `CreditTransaction`, `AiStudioJob`,
`AiStudioAsset`, `CreativeDirection` — all tenant-scoped except the package catalog.

**Endpoint groups**: `/api/ai-studio` (jobs, assets, library, link-to-product — `CanManageStore`),
`/api/ai-studio/credits` (balance, ledger, packages), `/api/ai-studio/directions` (catalog; CRUD is
SuperAdmin).

**Orchestration**: Hangfire (SQL-backed), dashboard at `/hangfire` (SuperAdmin).
**Provider**: `IAiImageProvider` seam — stub by default, fal.ai in production.
**Frontend**: `features/ai-studio/`, plus the credit wallet under `features/admin/subscription/` and
the direction catalog under `features/platform/`.

> **Everything else — lifecycle, credit math, the composer and creative-direction model, channels,
> library/export, provider config, DB schema — is in [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md).**
> Model ids and config keys live there only; they change too often to mirror here.
