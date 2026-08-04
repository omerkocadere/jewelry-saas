# KuyumSmart — Project Reference Guide

**Last Updated**: August 3, 2026

> High-level architectural reference — what exists and why. For deep implementation details see the specialist docs: [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md), [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md), [API-CLIENT.md](API-CLIENT.md), [CACHE-SYSTEM.md](CACHE-SYSTEM.md), [CONCURRENT-SESSION-LIMIT.md](CONCURRENT-SESSION-LIMIT.md), [COOKIE-AUTH-MIGRATION.md](COOKIE-AUTH-MIGRATION.md), [CROSS-TAB-AUTH-SYNC.md](CROSS-TAB-AUTH-SYNC.md), [DESIGN-SYSTEM.md](DESIGN-SYSTEM.md), [EF-GLOBAL-QUERY-FILTER-WARNING.md](EF-GLOBAL-QUERY-FILTER-WARNING.md), [I18N-GUIDE.md](I18N-GUIDE.md), [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md), [IMPERSONATION.md](IMPERSONATION.md), [INVENTORY-SCAN.md](INVENTORY-SCAN.md), [KUYUMSMART-CONTEXT.md](KUYUMSMART-CONTEXT.md), [PRICING-MODES.md](PRICING-MODES.md), [PWA-SETUP.md](PWA-SETUP.md), [SSE-SCALING.md](SSE-SCALING.md), [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md), [TRANSFER-REQUESTS.md](TRANSFER-REQUESTS.md), [ZPL.md](ZPL.md).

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
19. [Future Considerations](#future-considerations)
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
| `ISoftDeletable`     | Soft delete fields                               | Product, Store, Tenant                                                                                      |
| `ITenantEntity`      | Multi-tenant isolation (`int TenantId`)          | Product, Store, TenantCategorySetting, Subscription, Payment, InventoryStock, TransferRequest, Notification |
| `IMayBelongToTenant` | Optional tenant binding (`int? TenantId`)        | User (SuperAdmin has null TenantId)                                                                         |
| `IUser`              | Domain-level user contract (avoids Identity dep) | ApplicationUser                                                                                             |

### Result Pattern

All business operations return `Result` or `Result<T>`. No exceptions for business logic. Errors are defined as `static readonly` in `{Entity}Errors.cs`. `DeveloperMessage` is always in English; user-facing messages live in `AppTranslations.{tr|en|de}.json`.

### Core Entities

**Error types**: `Failure`, `Validation`, `Problem`, `NotFound`, `Conflict`, `Unauthorized`, `Forbidden`, `ServiceUnavailable`, `PaymentRequired` (402 — quota/balance shortfalls like insufficient AI Studio credits; distinct from `Conflict`, which is for resource-state conflicts)

Errors are defined as `static readonly` in `{Entity}Errors.cs`. `DeveloperMessage` is always in English (used as fallback by `ILocalizer`). User-facing localized messages live in `AppTranslations.{tr|en|de}.json` keyed by `Error.Code`.

### Product Entity

`Product` extends `FullAuditableEntity<int>` and implements `ITenantEntity`.

**Core fields**: `Code`, `TenantId`, `StoreId`, `CategoryId`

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
| `LabelZplTemplate`      | `string?`                       | Custom ZPL template for Zebra RFID label printing; supports placeholders `{PRODUCT_CODE}`, `{KARAT}`, `{WEIGHT}`, `{BRAND}`, `{QR_DATA}`, `{EPC}`, `{PRINT_COUNT}`; falls back to embedded ZD621R template when null |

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
| `SearchUsersQuery`          | `List<UserSearchDto>` | Autocomplete; max 20 results                                                             |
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
| `GetTenantReportQuery` | `TenantReportDto` | Cacheable (`CacheTags.TenantReport`), `ITenantScoped`; optional `StoreId` filter. Aggregates active products by purity, category, and store. Each grouping carries **two weight bases**: gross (`GrossWeight`, the scale reading) and pure/has (`NetWeight × fineness`). Store distribution is populated only when `StoreId` is null |

Both weight bases cover the same product set — `GramBased`, purity set, metal type matched — so table rows reconcile with their totals. `TotalWeightlessProducts` counts actives outside that set (FixedCost, or missing purity/metal/gross weight) so the gap between product count and weight totals is surfaced rather than silent. Gross totals carry no rounding (a sum of `decimal(9,2)` columns); pure totals round to 3 because the fineness multiplication produces a third decimal.

---

## Infrastructure Services

### ProductImageService (`Infrastructure/Services/Products/`)

Validates images via magic bytes, strips metadata, encodes every `ProductImageVariant` (Q80 for the Small/Medium tiles, Q90 for Large and Source) and uploads to S3 in parallel. Writes/deletes only — display URLs come from `ICloudFrontSigningService`. Shares the decode/validate/encode core (`ImageDecoder`, `WebpEncoding`, `ImageErrors` in `Services/Images/`) with AI Studio's `AiStudioAssetService`, so both pipelines use one Q90 quality standard with no duplicated logic. See [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md).

### ShortCodeService (Singleton)

Sqids-based encode/decode for `(tenantId, productId)` pairs — generates URL-safe short codes for QR product links.

### QRCodeService (Singleton)

QRCoder-based QR PNG generation optimized for small jewelry labels (low error correction for larger, bolder squares).

### ThermalLabelService

QuestPDF-based PDF label generation in Bone (70×10mm) and Flag (94×14mm) formats with optional sheet sizes. See [ZPL.md](ZPL.md) for ZPL/Zebra RFID printing.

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

### NotificationService (Singleton)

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
| **Reports**                | `/api/reports`                | Tenant report — product counts plus both weight bases per purity/category/store: gross (tartı, scale reading) and pure (has, `NetWeight × fineness`) |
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
│   │                     {tag}.service.ts (HttpClient) + {tag}.resource.ts (httpResource) + models/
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
│   ├── constants/      → API endpoints, app roles, error codes, language codes
│   ├── utils/          → form.utils (controlSignal, rawValueSignal), local-storage, media-query signal, navigation reset
│   └── data/           → LookupData (categories, karats, stores)
├── features/
│   ├── products/       → ProductList, ProductFormDialog, ProductDetail, ProductTrash, ProductMoveDialog, MarkAsSoldDialog, Kiosk
│   ├── transfers/      → TransferList, TransferDetailDialog (transfer-role.guard)
│   ├── inventory/      → InventoryScanList, InventoryScanReport, QrScanStart, QrScan
│   ├── ai-studio/      → Composer, Library, DirectionPicker, DownloadMenu (see AI-STUDIO-SYSTEM.md)
│   ├── stores/         → Store management
│   ├── auth/           → Login, Register
│   ├── admin/          → UserManagement, Subscription, Reports, TenantCategorySettings, TenantSettings
│   ├── platform/       → TenantManagement, PlatformUsers, Cache, ShortCodes, Dashboard, AiStudioDirections
│   ├── user-profile/   → Profile settings
│   ├── landing/        → Public marketing page
│   └── home/           → Dashboard/home
└── shared/
    ├── ui/             → PageHeader, DialogHeader, FilterPanel, StatCard, SummaryCard, ChartCard, AlertDialog, ImagePreview
    ├── components/     → FieldErrors, ExchangeRateBar, EntityAutocomplete (+ tenant/user), Turnstile, ExpandPanel
    ├── forms/          → submitToApi (Signal Forms → API errors), validators, field-error helpers
    ├── pipes/          → AppCurrencyPipe, GramPipe (locale-aware gram formatting), RelativeTimePipe
    ├── utils/          → DateRangeBinding, image compression, SSE utils, phone/url helpers
    ├── types/          → Shared unions (alert severity, palette)
    ├── constants/      → Currency and demo constants
    └── validators/     → Custom form validators
```

### Key Patterns

| Pattern                 | Implementation                                                                             |
| ----------------------- | -------------------------------------------------------------------------------------------- |
| Standalone components   | No NgModules                                                                               |
| Signal-based reactivity | `signal()`, `computed()`, `linkedSignal()`, `debounced()`                                  |
| Functional DI           | `inject()` over constructor injection                                                      |
| Template separation     | `templateUrl: './component.html'`                                                          |
| Reactive reads          | Generated `get*Resource()` (`httpResource`); `rxResource` where the request must be skippable |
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
  /home              → Home
  /profile           → UserProfile
  /payment           → SubscriptionPayment
  /products          → ProductList
  /products/trash    → ProductTrash
  /inventory         → InventoryScanList (RFID + QR scan history)
  /inventory/:id     → InventoryScanReport
  /inventory/qr-scan-start → QrScanStart
  /inventory/qr-scan/:id   → QrScan (live scanning with SSE push)
  /transfers               → TransferList [transferRoleGuard — TenantAdmin or StockOfficer]

  [adminGuard] /admin/...
    /users                    → UserManagement
    /subscription             → SubscriptionReports
    /tenant-category-settings → TenantCategorySettings
    /reports                  → Reports
    /settings                 → TenantSettings

  [superAdminGuard] /platform/...
    /tenants           → TenantManagement
    /users             → PlatformUserManagement
    /cache             → CacheManagement
    /shortcodes        → ShortcodeUtility
    /dashboard         → Dashboard
    /ai-studio-directions → AiStudioDirections (creative direction catalog: thumbnails + activation)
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
`{tag}.service.ts` (`HttpClient`, all verbs) and `{tag}.resource.ts` (`httpResource`, GET only) —
plus one `models/` file per DTO, enum and `*Params` type. Params are a single PascalCase object;
annotate it with its `Get*Params` type so a renamed backend field becomes a compile error.

```powershell
# Terminal 1 — keep running
cd src/backend/Api && dotnet run

# Terminal 2 — regenerate client
cd src/angular && npm run api
```

> **Never edit anything under** `src/angular/src/app/core/api/` — it is regenerated.

> For Orval configuration, generated shapes, base-URL handling, and the reads-vs-commands rule, see [API-CLIENT.md](API-CLIENT.md). The retired NSwag output (`api-client.ts`) is frozen in the same folder until its last call sites move over.

---

## Pricing System

> Full reference: [PRICING-MODES.md](PRICING-MODES.md)

Two pricing modes: `GramBased` (metal weight × fineness × rate × margin) and `FixedCost` (cost × conversion × margin). `GetProductsQuery` builds SQL-side price sort expressions before pagination. `ScanProductQuery` strips pricing internals for non-owner callers.

---

## Image Management (S3)

> Full reference — pipeline, frontend compression, size variants, CloudFront CDN, S3 key pattern, orphan handling, configuration: [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md).

Upload pipeline: magic byte validation → AutoOrient → metadata strip → 4 WebP variants (`ProductImageVariant`: small/medium Q80 tiles, large + source Q90) → parallel S3 upload. The decode/validate/encode core lives in `Infrastructure/Services/Images/` (`ImageDecoder`, `WebpEncoding`, `ImageErrors`) and is shared by both `ProductImageService` and AI Studio's `AiStudioAssetService` — one Q90 / 2048px source standard (`WebpEncoding.SourceMaxDimension`), no duplicated logic. Frontend pre-compresses to WebP Q90/2048px via the shared `compressImageToWebp` helper (used by product upload **and** AI Studio) before upload (~75–85% bandwidth reduction). Key pattern: `{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp`. Orphan handling is **accept + observe**: a failed S3 delete only leaves cost-only orphans (no integrity risk) and is not actively reclaimed — it is counted once at the storage choke point (`S3ObjectStorage.DeleteManyAsync`) via the `StorageDeletionsFailed` OpenTelemetry counter for monitoring/alerting. Cleanup deletes (`IProductImageService.DeleteProductImagesAsync`, `IAiStudioAssetService.DeleteJobAssetsAsync`) are best-effort/fire-and-forget.

**Frontend rendering** uses `NgOptimizedImage` — Small (160px) thumbnails, Medium (640px) grid cards and zoom preview, Large (1600px) detail main image — each surface binding one fixed variant (no responsive `srcset`; the backend already ships only the variant each surface needs). The app-wide `IMAGE_LOADER` is a pass-through (CDN has no on-the-fly resizing), above-the-fold images are marked `priority` for LCP, and a CDN preconnect is a static `<link>` in `index.html`. See [IMAGE-MANAGEMENT.md §8](IMAGE-MANAGEMENT.md#8-frontend-rendering-ngoptimizedimage).

---

## Label Generation

> For ZPL / Zebra RFID printing details, templates, and EPC format, see [ZPL.md](ZPL.md).

PDF labels via `POST /api/products/labels` — QuestPDF, Bone (70×10mm) or Flag (94×14mm) format, optional sheet sizes (A4/A5/Letter). ZPL labels via `POST /api/products/labels/zpl` — Zebra direct print using tenant-configured or default ZD621R template.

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

## Future Considerations

### Image & Storage

- **BlurHash Placeholders**: Progressive loading UX during image fetch
- **Automatic Trash Cleanup**: Background job to auto-delete products past 30-day retention

### Labels & Printing

- **Label Designer**: Visual ZPL template builder for tenants
- **DYMO Direct Printer Integration**: DPL protocol support (Zebra/ZPL already implemented)

### Product Features

- **Bulk Import/Export**: CSV/Excel product import with validation
- **Product History Timeline**: Audit log showing all state transitions
- **AI-Enhanced Images**: ✅ Delivered as **AI Studio** — see [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md)
- **Social Media Publishing**: Facebook, Instagram, X integration for product marketing

### Platform

- **Demo Data Generation**: Automated trial tenant setup with sample products
- **Tenant Logo Upload**: S3-based tenant branding
- **User Profile Photos**: S3-based profile images
- **Email Service**: SMTP integration for email confirmation, password reset, notifications
- **Impersonation Audit Log**: Persistent `ImpersonationLog` table for compliance (SOC 2, GDPR)
- **CloudWatch/Application Insights**: Enhanced observability for S3 operations and rate provider health

---

## AI Studio

AI Studio turns a single product photo into creative-direction-driven premium variations, sold via a prepaid credit wallet. It is a self-contained subsystem with its own full reference.

> **Full reference (entities, lifecycle, credit math, creative direction catalog, library/export, fal.ai provider, Hangfire orchestration, config): [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md).**

**Access model (two axes):** the `TenantModules.AiStudio` plan flag gates visibility/access — enforced automatically on every job-creation command via the `IRequiresModule` marker + `ModuleGateBehaviour` pipeline behavior (see [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md)); a prepaid **credit balance** (decimal: 1.0 credit per standard variation, 1.5 per premium 2K variation, 1.0 per Print/4K upscale) gates generation. Both are required. Failure responses are distinct: module not enabled → 403 `Forbidden`; insufficient credit → 402 `PaymentRequired`; a state conflict like re-upscaling an existing 4K master → 409 `Conflict`.

**Domain (new entities, all under `Domain/AiStudio/`):** `CreditPackage` (catalog), `CreditLot` (`ITenantEntity`, balance source, rowversion, FIFO by expiry), `CreditTransaction` (`ITenantEntity`, immutable ledger), `AiStudioJob` (`ITenantEntity`, forward-only lifecycle), `AiStudioAsset` (`ITenantEntity`, rendered variation with per-variation provenance), `CreativeDirection` (`Domain/AiStudio/Studio/Directions/`, the creative direction catalog: 10 jeweler-facing concrete-presentation directions plus a hidden `auto` row and 3 retired/inactive rows kept for provenance — a loose "world" the composer reinterprets on every generation, not a frozen scene; carries a `SurfaceMode` (`Grounded` / `Seamless` / `ConceptLed`) — the one physical fact the free-text direction sentence cannot state reliably enough to build a prompt on, so the composer picks its contact-shadow/reflection clause from it rather than from the planner's prose; mechanics in Creative layer below).

**Domain enums (AI Studio):** `AngleFreedom` (`SourceClose` / `Subtle`) sits in `Domain/AiStudio/Studio/AngleFreedom.cs` beside its `AngleBudget` policy — the same pairing as `AiStudioChannel` / `AiStudioChannels` — and is persisted per asset as `AiStudioAsset.Angle` (int; never reorder). `SurfaceMode` sits beside `CreativeDirection` in `Directions/`.

**Creative layer (render):** a **creative-direction** model (`CreativeDirection`: 10 jeweler-facing concrete-presentation directions plus a hidden `auto` row — each a loose "world" the composer reinterprets on every generation, carrying only a direction sentence + avoid list, with no prop/palette/light pools) feeds a single-brain **deterministic** composer (`ISceneComposer` → `DirectionComposer`, pure, no LLM) backed by the evidence-tagged `JewelryIdentityRules` knowledge base — a vendor-aligned, short prompt (identity lock EARLY + one-sentence closing guard, both language-agnostic; the user-direction is only whitespace-normalized). Set-level diversity comes from `ICreativeSetPlanner` — a vision LLM (Claude Haiku 4.5 default, OpenAI gpt-5-mini config-switchable) that plans all of a job's variations from the source image in one call as structured `CreativeScenePlan`s, and in the same call detects the product's `JewelryType` (ring/necklace/earring/bracelet/set + `Unknown` fallback — category-derived on the product path, vision-detected on the upload path; **no manual type picker**) and `MetalColour` (yellow/white/rose gold/two-tone/other + `Unknown`), the latter feeding a positive metal-colour lock into the render `system_prompt`. A **channel** axis (`AiStudioChannel` → aspect ratio, quality `AiImageTier`, credit cost via the `AiStudioChannels` single source of truth) is fully independent of the look. Each `AiStudioAsset` records provenance (`ModelId`/`Seed`/`ComposedPrompt`/`RecipeJson` (a `RenderRecipe`: direction + `CreativeScenePlan` + angle freedom + the user's free-text direction)/`CreativeDirectionKey`/`Channel`/`Tier`/`JewelryType`) that powers favorites and **recipe-reuse** ("generate in the style of this image" — a saved `RenderRecipe` re-applied to a new product). One universal create flow (direction gallery + always-visible free text); partial success delivers the winners and auto-refunds only the failed variations. Result cards also expose a paid, identity-locked **regenerate** menu (similar / bolder / simpler / different-angle — each a canned iterate-edit) plus a **"product changed"** analytics-only signal (`AiStudioAssetEventType.ProductChanged` via `assets/{id}/product-changed` — no free re-render). Full mechanics: [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §5.

**API endpoint groups:** `/api/ai-studio` (jobs, `jobs/from-product` (product-path render: the source is an existing `ProductImage`'s stored `_source.webp` copied server-side — no client re-upload; `JewelryType` auto-fills from the product category via `JewelryTypeResolver`), `jobs/edit` (iterate-edit: one finished asset + ONE instruction → a single edited variation; channel/type/cost inherited from the source asset; `AiStudioJob.Kind=Edit` + `SourceAssetId` + `EditInstruction`, background removal skipped, the asset's stored image referenced in place — no S3 copy), `jobs/upscale` (Print/4K: the SAME image pixel-upscaled to a print-grade master via the configured pixel-upscale model — never regenerated; flat 1 credit (`AiStudioChannels.UpscaleCreditCost`); `Kind=Upscale` reuses the edit columns; upscaling an upscale → 409 `AlreadyUpscaled`), channels, `assets/{id}` (single-asset summary: signed URL + channel — refresh-proof edit mode), library, download, delete, favorite, link (optional `replaceProductImageId` = replace flow: the new image takes over the chosen gallery slot, old row removed in the same SaveChanges, old S3 objects cleaned post-commit) — `CanManageStorePolicy` = TenantAdmin + StockOfficer), `/api/ai-studio/credits` (packages CRUD = SuperAdmin, purchase = SuperAdmin, balance = CanManageStoreOrSuperAdmin (everyone who can render sees the wallet), ledger = TenantAdminOrSuperAdmin), `/api/ai-studio/directions` (list = any auth; CRUD + thumbnail upload/remove = SuperAdmin — thumbnails are stored under versioned S3 keys and owned exclusively by the upload/remove endpoints, never passed as raw keys in Create/Update).

**Orchestration:** Hangfire (SQL-backed) — the create handler enqueues via `IAiStudioJobQueue`; `AiStudioJobRunner` composes the render plan + executes; `CreditExpirySweeper` runs daily as a recurring job. Dashboard at `/hangfire` (SuperAdmin only).

**Provider:** `IAiImageProvider` seam — `StubAiImageProvider` (default) or `FalAiImageProvider` (per-tier config-driven edit model, default `fal-ai/nano-banana-2/edit`, + BiRefNet v2 background removal (kept but **default OFF** — `SkipBackgroundRemoval` defaults to `true`, direct-edit), + a configurable pixel upscaler for Print/4K — `UpscaleModelId` (default `fal-ai/seedvr/upscale/image`) / `UpscaleTargetLongEdge` config, factor computed from the actual source size), selected by `AiStudio:Provider` config.

**Frontend:** `features/ai-studio/` (universal create flow in a **gallery-first layout** — the competitor-standard pattern: a top strip for the input & output shape (source photo · channel/format picker · variation count — **no product-type picker**, type is always resolved server-side), the big cover-tile **direction gallery as the center stage** (`direction-picker` — a flat grid of creative directions with description tooltips), and a sticky bottom action bar (always-visible free text · cost + generate); while a job lives the center stage swaps to channel-aspect skeleton cards, then plain numbered ("Variation N") result cards; a "?" header button opens the help drawer (`ai-studio-guide`: how-it-works, source-photo shooting tips, creative directions, credits); partial-success notice; **product mode** via `?productId=` — the product detail's ✨ button opens the page with a gallery source picker, one-click "add to product" on each finished variation, and a replace picker when the 5-image gallery is full; **edit mode** via `?editFrom=` — "Düzenle" on library tiles and result cards collapses the panel to a single instruction box (channel/aspect/cost inherited from the source asset; composes with product mode); **Print/4K** — a "4K" action on library tiles (in-place job + polling + "4K" badge on masters; `IsUpscale` flag) and on result-card hovers, both behind a 1-credit confirm dialog; library with favorites + "generate in this style" + "Düzenle") + `features/admin/subscription/credit-wallet/` (balance card, ledger, manual purchase) + `features/platform/ai-studio-directions/` (SuperAdmin creative direction catalog management: thumbnail upload/replace/remove, direction activation).
