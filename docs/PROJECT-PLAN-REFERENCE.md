# KuyumSmart — Product & Visibility System Reference Guide

**Last Updated**: June 4, 2026

> Comprehensive reference for the product management, image storage, label generation, pricing, and visibility subsystems. For other subsystem docs see: [CACHE-SYSTEM.md](CACHE-SYSTEM.md), [CLOUDFRONT-SIGNED-URLS.md](CLOUDFRONT-SIGNED-URLS.md), [CONCURRENT-SESSION-LIMIT.md](CONCURRENT-SESSION-LIMIT.md), [COOKIE-AUTH-MIGRATION.md](COOKIE-AUTH-MIGRATION.md), [CROSS-TAB-AUTH-SYNC.md](CROSS-TAB-AUTH-SYNC.md), [DESIGN-SYSTEM.md](DESIGN-SYSTEM.md), [FIXED-PRICE-PRICING-MODE.md](FIXED-PRICE-PRICING-MODE.md), [I18N-GUIDE.md](I18N-GUIDE.md), [IMPERSONATION.md](IMPERSONATION.md), [INVENTORY-SCAN.md](INVENTORY-SCAN.md), [LOGOUT-MECHANISM-REVIEW.md](LOGOUT-MECHANISM-REVIEW.md), [NSWAG-CONFIG-AUDIT.md](NSWAG-CONFIG-AUDIT.md), [PWA-SETUP.md](PWA-SETUP.md), [SSE-SCALING.md](SSE-SCALING.md), [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md).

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
| QRCoder              | QR code PNG generation (600px target, ECCLevel.L)                                                                                                                                                                                                 |
| QuestPDF             | Thermal label PDF generation (Bone: 70×10mm)                                                                                                                                                                                                      |
| Sqids                | Short code encoding/decoding (case-insensitive)                                                                                                                                                                                                   |
| SixLabors.ImageSharp | Image resizing, format conversion, metadata stripping — **Community license expires 2027-08-17** (ID: `ctm_01krt8as09p4p1mzt86132m5xn`; renew at https://licensing.sixlabors.com — upgrade to Commercial if annual gross revenue exceeds $1M USD) |
| Serilog              | Structured logging                                                                                                                                                                                                                                |
| HybridCache          | L1 (memory) + L2 (distributed) caching                                                                                                                                                                                                            |

### Frontend

| Technology      | Purpose                                              |
| --------------- | ---------------------------------------------------- |
| Angular 21      | Standalone components, signal-based reactivity       |
| PrimeNG 21      | UI component library (DataTable, Dialog, FileUpload) |
| Tailwind CSS v4 | Utility-first styling + `tailwindcss-primeui`        |
| Transloco v8    | i18n (Turkish, English, German)                      |
| NSwag           | Type-safe API client generation from OpenAPI spec    |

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

| Interface            | Purpose                                          | Implementers                                                                 |
| -------------------- | ------------------------------------------------ | ---------------------------------------------------------------------------- |
| `IAuditableEntity`   | Created/Modified tracking                        | All auditable entities                                                       |
| `ISoftDeletable`     | Soft delete fields                               | Product, Store, Tenant                                                       |
| `ITenantEntity`      | Multi-tenant isolation (`int TenantId`)          | Product, Store, TenantCategorySetting, Subscription, Payment, InventoryStock |
| `IMayBelongToTenant` | Optional tenant binding (`int? TenantId`)        | User (SuperAdmin has null TenantId)                                          |
| `IUser`              | Domain-level user contract (avoids Identity dep) | ApplicationUser                                                              |

### Result Pattern

All business operations return `Result` or `Result<T>`. No exceptions for business logic.

```csharp
public record Error(string Code, string DeveloperMessage, ErrorType Type)
{
    public object[]? Parameters { get; init; }  // For localization interpolation
}
```

**Error types**: `Failure`, `Validation`, `Problem`, `NotFound`, `Conflict`, `Unauthorized`, `Forbidden`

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

Fields: `ProductId`, `ImageKey` (S3 object key), `DisplayOrder`, `OriginalFileName`

Main image = `DisplayOrder == 1`.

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

| Entity                          | Base Class                          | Purpose                                                                                                                                                                                                |
| ------------------------------- | ----------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Store`                         | FullAuditableEntity                 | Jewelry shop/branch within a tenant                                                                                                                                                                    |
| `ExchangeRate`                  | BaseEntity                          | Currency exchange rate snapshots                                                                                                                                                                       |
| `Subscription`                  | BaseAuditableEntity                 | Tenant subscription (status computed)                                                                                                                                                                  |
| `SubscriptionPeriod`            | BaseAuditableEntity                 | Billing period within a subscription                                                                                                                                                                   |
| `Payment`                       | BaseAuditableEntity                 | Subscription payment record                                                                                                                                                                            |
| `OrphanedS3Image`               | BaseAuditableEntity                 | Tracks failed S3 deletions for retry                                                                                                                                                                   |
| `InventoryStock`                | BaseAuditableEntity + ITenantEntity | Inventory scan session header (RFID or QR); enforces one-open-per-store via filtered unique index                                                                                                      |
| `InventoryStockDetail`          | BaseAuditableEntity                 | Scanned product detail row — one per scanned item per session; no direct TenantId (isolation via parent)                                                                                               |
| `InventoryStockProductSnapshot` | BaseEntity                          | Point-in-time product state captured at scan-open (Stock rows) and scan-close (Surplus rows); includes denormalized `ImageKey` to avoid join back to `ProductImages` at query time; no direct TenantId |
| `InventoryStockParticipant`     | (composite PK entity)               | Tracks per-user scan activity `(InventoryStockId, UserId)`; no direct TenantId (isolation via parent)                                                                                                  |

> For full InventoryStock / QR scan workflow, entities, SSE events, and endpoints see [INVENTORY-SCAN.md](INVENTORY-SCAN.md).

---

## Application Layer

### MediatR Pipeline Behaviors (Ordered)

1. **UnhandledExceptionBehaviour** — Catches/logs unhandled exceptions, rethrows
2. **LoggingBehaviour** — Logs request processing start/completion
3. **ValidationBehaviour** — FluentValidation; returns `ValidationError` on failure
4. **TenantValidationBehaviour** — Ensures `ITenantScoped` requests have valid TenantId
5. **PerformanceBehaviour** — Logs warning if request exceeds 500ms
6. **CachingBehaviour** — Stampede-safe query caching with tenant isolation
7. **CacheInvalidationBehaviour** — Invalidates cache tags after successful commands

### Cross-Cutting Interfaces

| Interface            | Purpose                                                         |
| -------------------- | --------------------------------------------------------------- |
| `ICacheableQuery`    | Marks queries for caching (provides CacheKey, Tags, Expiration) |
| `ICacheInvalidating` | Marks commands that invalidate cache tags                       |
| `ITenantScoped`      | Auto-validates tenant context in pipeline                       |

### Product Handlers

#### Queries

| Handler                   | Returns                            | Notes                                                                      |
| ------------------------- | ---------------------------------- | -------------------------------------------------------------------------- |
| `GetProductsQuery`        | `PaginatedList<ProductSummaryDto>` | Filters, SQL-side price sort, tenant-scoped, cached                        |
| `GetProductByIdQuery`     | `ProductDto`                       | Full detail with all images                                                |
| `ScanProductQuery`        | `ProductDto`                       | Unified ShortCode + CustomBarcode scan; public / owner / SuperAdmin access |
| `GetDeletedProductsQuery` | `PaginatedList<DeletedProductDto>` | Trash view with remaining days & restorability                             |
| `GetCategoriesQuery`      | `List<CategoryDto>`                | Categories list for dropdowns                                              |

#### Commands

| Handler                              | Returns               | Notes                                                                                   |
| ------------------------------------ | --------------------- | --------------------------------------------------------------------------------------- |
| `CreateProductCommand`               | `int` (product ID)    | Subscription limit check, S3 image upload, ShortCode generation                         |
| `UpdateProductCommand`               | `Result`              | Complex image reordering (ImageOrderParser), mode transitions                           |
| `DeleteProductCommand`               | `Result`              | Moves to trash (`State=Deleted`, sets `TrashedAt`)                                      |
| `RestoreProductCommand`              | `Result`              | Restores from trash, validates 30-day window                                            |
| `BulkPermanentDeleteProductsCommand` | `BulkDeleteResultDto` | Hard-deletes products + S3 images                                                       |
| `BulkDeleteProductsCommand`          | `BulkDeleteResultDto` | Soft-deletes a list of products (`State=Deleted`)                                       |
| `BulkMoveProductsToStoreCommand`     | `BulkMoveResultDto`   | Moves products in bulk to a target store                                                |
| `EmptyTrashCommand`                  | `BulkDeleteResultDto` | Empties entire trash, requires TenantId for SuperAdmin                                  |
| `MarkAsSoldCommand`                  | `Result`              | State: Active → Sold; records sale snapshot fields                                      |
| `MarkAsAvailableCommand`             | `Result`              | State: Sold → Active                                                                    |
| `GenerateProductLabelsCommand`       | `byte[]` (PDF)        | QR code + QuestPDF thermal labels                                                       |
| `GenerateProductLabelsZplCommand`    | `string` (ZPL)        | ZPL batch for Zebra direct print; uses `IZplLabelRenderer`; respects `LabelZplTemplate` |

### Product DTOs

| DTO                 | Usage                                | Key Fields                                                         |
| ------------------- | ------------------------------------ | ------------------------------------------------------------------ |
| `ProductBaseDto`    | Abstract base                        | Code, PricingMode, MetalType, Purity, weights, prices, state flags |
| `ProductDto`        | Detail view (extends ProductBaseDto) | + ProfitMargin?, Description, Images[], IsOwner, AccessWarnings    |
| `ProductSummaryDto` | List view (extends ProductBaseDto)   | + ProfitMargin, MainImage (small/medium URLs)                      |
| `DeletedProductDto` | Trash view                           | Code, Category, MainImageUrl, RemainingDays, CanRestore            |
| `ProductImageDto`   | Image entry                          | ImageKey, DisplayOrder, SmallUrl, MediumUrl, LargeUrl              |

### ProductEnrichment (Static Helpers)

- `CalculatePrice(product, profitMargin, ctx)` — Returns `(decimal price, DisplayCurrency currency)`
- `EnrichCategoryName(dto, localizer)` — Localizes category names
- `EnrichMetalRateDisplay(dto, ctx)` — Populates metal rate display fields
- `EnrichDetailImages(dto, s3Service)` — Attaches presigned S3 URLs to images

### PriceCalculationContext

Immutable snapshot: `Metals` (GoldRate?, SilverRate?), `DisplayCurrency`, `ConversionRates` dictionary.

Fetched **once per query** and reused across all items (no N+1).

### Key Application Interfaces

| Interface                   | Location                                                  | Purpose                                            |
| --------------------------- | --------------------------------------------------------- | -------------------------------------------------- |
| `IApplicationDbContext`     | `Common/Interfaces/IApplicationDbContext.cs`              | DbSets, SaveChanges, Transactions                  |
| `ICurrentUser`              | `Common/Interfaces/Authentication/ICurrentUser.cs`        | UserId, TenantId, IsSuperAdmin, ImpersonatorId     |
| `IUserManager`              | `Common/Interfaces/Authentication/IUserManager.cs`        | User CRUD, role management, sign-in/impersonation  |
| `IS3ImageService`           | `Common/Interfaces/Services/IS3ImageService.cs`           | Upload, delete, presigned URLs (4 size variants)   |
| `IShortCodeService`         | `Common/Interfaces/Services/IShortCodeService.cs`         | Sqids `Encode` + `TryDecode` (TenantId, ProductId) |
| `IExchangeRateService`      | `Common/Interfaces/Services/IExchangeRateService.cs`      | Metal rates, conversion rates, status              |
| `ICacheService`             | `Common/Interfaces/ICacheService.cs`                      | Get/set/invalidate with tag-based scoping          |
| `IZplLabelRenderer`         | `Common/Interfaces/Services/IZplLabelRenderer.cs`         | Renders ZPL batches for Zebra RFID printers        |
| `ICloudFrontSigningService` | `Common/Interfaces/Services/ICloudFrontSigningService.cs` | Generates signed CloudFront URLs for S3 images     |
| `IQrScanEventBus`           | `Common/Interfaces/Services/IQrScanEventBus.cs`           | In-process pub/sub bus for QR scan SSE streams     |

### Other Application Handlers

#### User Handlers

| Handler                     | Returns               | Auth     | Notes                              |
| --------------------------- | --------------------- | -------- | ---------------------------------- |
| `SearchUsersQuery`          | `List<UserSearchDto>` | Any auth | Autocomplete; max 20 results       |
| `UpdateUserLanguageCommand` | `Result`              | Any auth | Sets preferred UI language on user |

#### Tenant Handlers (Admin)

| Handler                            | Returns                    | Auth        | Notes                                                         |
| ---------------------------------- | -------------------------- | ----------- | ------------------------------------------------------------- |
| `GetAllTenantsQuery`               | `PaginatedList<TenantDto>` | SuperAdmin  | Filtered/sorted tenant list                                   |
| `SearchTenantsQuery`               | `List<TenantSearchDto>`    | SuperAdmin  | Lightweight name autocomplete                                 |
| `SetTenantVipCommand`              | `Result`                   | SuperAdmin  | Toggles `Tenant.IsVip`; invalidates subscription status cache |
| `GetTenantSettingsQuery`           | `TenantSettingsDto`        | Any auth    | Reads current tenant's settings                               |
| `UpdateAllowPublicProductsCommand` | `Result`                   | TenantAdmin | Toggles `TenantSettings.AllowPublicProducts`                  |

#### Subscription Handlers

| Handler                        | Returns                 | Auth         | Notes                                      |
| ------------------------------ | ----------------------- | ------------ | ------------------------------------------ |
| `GetSubscriptionByTenantQuery` | `SubscriptionDetailDto` | TenantAdmin+ | Full details including period history      |
| `GetUsageQuery`                | `UsageInfoDto`          | TenantAdmin+ | Current usage vs plan limits               |
| `CreateSubscriptionCommand`    | `int`                   | SuperAdmin   | Creates initial subscription for tenant    |
| `RecordPaymentCommand`         | `int`                   | SuperAdmin   | Records a payment against the subscription |
| `UpdateSubscriptionCommand`    | `Result`                | SuperAdmin   | General subscription update                |
| `ChangeSeatCountCommand`       | `Result`                | SuperAdmin   | Updates seat count                         |
| `CancelSubscriptionCommand`    | `Result`                | SuperAdmin   | Marks for cancellation at period end       |
| `UndoCancellationCommand`      | `Result`                | SuperAdmin   | Reverts pending cancellation               |

#### Subscription Plan Handlers (SuperAdmin only)

| Handler                            | Returns                              | Notes                           |
| ---------------------------------- | ------------------------------------ | ------------------------------- |
| `GetAllSubscriptionPlansQuery`     | `IReadOnlyList<SubscriptionPlanDto>` | Supports `activeOnly` filter    |
| `CreateSubscriptionPlanCommand`    | `int`                                | Creates new plan                |
| `UpdateSubscriptionPlanCommand`    | `Result`                             | Updates plan fields             |
| `SetSubscriptionPlanActiveCommand` | `Result`                             | Activates or deactivates a plan |

#### Admin / Platform Handlers

| Handler                       | Returns                 | Notes                                          |
| ----------------------------- | ----------------------- | ---------------------------------------------- |
| `GetDashboardStatisticsQuery` | `DashboardDto`          | Platform-wide metrics for SuperAdmin dashboard |
| `EncodeShortCodeQuery`        | `string`                | Utility: encode tenantId + productId           |
| `DecodeShortCodeQuery`        | `ShortCodeDecodeResult` | Utility: decode and validate short code        |

#### InventoryStock Handlers

**Queries** — all `ITenantScoped`:

| Handler                         | Returns                                  | Notes                                                                                                                                  |
| ------------------------------- | ---------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------- |
| `GetInventoryStocksQuery`       | `PaginatedList<InventoryStockReportDto>` | Paginated; filters: `StoreId`, `DateOn`, `ScanTypes[]`, `Statuses[]`, `ScannedByUserIds[]`                                             |
| `GetInventoryScanReportQuery`   | `InventoryStockReportDto`                | Full report for a single scan session; runs a second runtime GROUP BY over `InventoryStockProductSnapshots` to populate `purityBreakdowns` (per-MetalType/Karat aggregate counts and weights for all 7 report categories) |
| `GetInventoryScanProductsQuery` | `PaginatedList<InventoryProductDto>`     | Scanned products; filters: `InventoryStockId`, `ProductType`, `CategoryName`, `MetalType`, `StoreId`, `State`                          |
| `GetQrScanLiveQuery`            | `QrScanLiveDto`                          | Internal snapshot used by SSE handler (`StreamQrScanEvents`) to emit `initial-state` on connect; not exposed as a public REST endpoint |

**Commands** — all `ITenantScoped`:

| Handler                     | Returns  | Notes                                                                                              |
| --------------------------- | -------- | -------------------------------------------------------------------------------------------------- |
| `StartQrScanCommand`        | `int`    | Creates scan session + bulk `Stock` snapshot via raw SQL; registers initiator as first participant |
| `JoinQrScanCommand`         | `Result` | Adds current user as participant; idempotent                                                       |
| `RegisterQrScanItemCommand` | `Result` | Resolves by `ShortCode` or `ProductCode`; upserts participant record; publishes SSE event          |
| `FinalizeQrScanCommand`     | `Result` | Closes session; computes Found/Missing/Surplus/StateChanged counts                                 |
| `CancelQrScanCommand`       | `Result` | Cancels open session; publishes `status-changed` SSE event                                         |

---

## Infrastructure Services

### S3ImageService

- Validates image format via **magic bytes** (JPEG, PNG, WebP); rejects invalid files
- Strips EXIF/XMP/ICC/IPTC metadata
- Resizes **in parallel** to 4 variants: small (100px), medium (400px), large (800px), original
- Converts all output to JPEG
- Key pattern: `{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp` (prefix configured via `AWS:S3:ImageKeyPrefix`, default: `product-images`)
- Image URLs are **CloudFront Signed URLs** (daily-snap expiry: midnight UTC next day) — see [CLOUDFRONT-SIGNED-URLS.md](CLOUDFRONT-SIGNED-URLS.md)

### ShortCodeService (Singleton)

- Uses **Sqids** library with lowercase alphabet + configurable `MinLength`
- `Encode(tenantId, productId)` → short alphanumeric string
- `TryDecode(code, out tenantId, out productId)` → round-trip validation (re-encodes decoded values and compares; returns `false` on any mismatch or invalid input)
- Thread-safe, case-insensitive (normalizes input to lowercase before decode)

### QRCodeService (Singleton)

- QRCoder with `ECCLevel.L` (7% error correction) — fewer modules → larger, bolder squares on small jewelry labels
- Target output: 600px → actual ~580px for typical product URLs (version 3, 29 modules × ppm 20)
- ppm = `pixelSize ÷ module count` with `Math.Max(1, ...)` — no artificial upper cap
- 600px is safe for both 300 DPI (2:1 downscale, clean) and 600 DPI (~1:1, negligible upscale) printers
- Max URL length: 2,953 bytes (Version 40, ECCLevel.L)

### ThermalLabelService

- QuestPDF-based PDF generation
- Delegates layout to `LabelDocumentFactory`
- `LabelType.Bone`: 70×10mm `[Face₁ 30mm | Neck 10mm | Face₂ 30mm]`
- `LabelType.Flag`: 94×14mm `[Flag body with fold-over design]`
- `LabelSheetSize`: None (single), A4, A5, Letter
- QR codes generated in parallel before PDF rendering

### ExchangeRateService (Scoped)

- **One DB query per HTTP request** (request-scoped snapshot via HybridCache)
- Anomaly detection against configurable rolling-average window
- Primary provider: Harem Altın; fallback: Altınkaynak
- 9 currency pairs: `XAU_TRY`, `XAU_USD`, `XAU_EUR`, `XAG_TRY`, `XAG_USD`, `XAG_EUR`, `USD_TRY`, `EUR_TRY`, `EUR_USD`

### CacheService (HybridCache)

- **L1** (in-memory): 10 min local expiration (always active)
- **L2** (distributed): 30 min expiration (active only when a distributed cache provider is registered — environment-dependent)
- Tag-based invalidation
- Tenant-scoped cache keys: `"t:{tenantId}:{key}"` (both key and tag names prefixed)

### QrScanEventBus (Singleton)

`IQrScanEventBus` / `QrScanEventBus` — in-process push event bus for QR inventory scan SSE streams.

- `Dictionary<int, List<Channel<QrScanBusEvent>>>` keyed by scan ID; C# 13 `Lock` for thread safety
- `Subscribe(scanId)` — allocates a `Channel<QrScanBusEvent>` and registers it for the scan; returns the `ChannelReader`
- `Unsubscribe(scanId, reader)` — removes the reader when the SSE connection closes
- `Publish(scanId, event)` — writes to all active `ChannelWriter`s for the given scan
- `Close(scanId)` — calls `TryComplete()` on all writers, cleanly terminating every `ReadAllAsync` stream
- Abstraction point: swapping `QrScanEventBus` for a Redis Pub/Sub implementation requires no handler or endpoint changes — see [SSE-SCALING.md](SSE-SCALING.md)

### ZPL Label Renderer

`IZplLabelRenderer` / `ZplLabelRenderer` — renders ZPL batches for Zebra RFID printers (e.g. ZD621R).

- `ZplTemplateRenderer` handles placeholder substitution: `{PRODUCT_CODE}`, `{KARAT}`, `{WEIGHT}`, `{BRAND}`, `{QR_DATA}`, `{EPC}`, `{PRINT_COUNT}`
- `EpcGenerator` generates RFID EPC values for Zebra label encoding
- `DefaultZplTemplate` — embedded fallback template for ZD621R RFID printer (used when `TenantSettings.LabelZplTemplate` is null)
- Invoked by `GenerateProductLabelsZplCommand` in the Application layer

### OpenTelemetry / Telemetry

- `KuyumSmartTelemetry` — static class providing `ActivitySource` and `Meter` for distributed tracing and metrics
- `BusinessMetricsService` — singleton `BackgroundService` that publishes OpenTelemetry gauges every 180 seconds:
  - `kuyumsmart.tenants.active` — count of active tenants
  - `kuyumsmart.subscriptions.status` — subscription status breakdown

### QrScanAutoCancelService

Singleton `BackgroundService` that sweeps every 5 minutes and auto-cancels any open QR scan session idle longer than 1 hour.

- Protects the "one open QR scan per store" filtered unique index from being permanently blocked by crashed or abandoned clients
- Uses `.IgnoreQueryFilters()` — no current-user context on the background thread; the global tenant filter would otherwise return nothing
- Catch-and-log pattern per sweep: a transient DB error never crashes the host
- Registered via `services.AddHostedService<QrScanAutoCancelService>()` in `Infrastructure/DependencyInjection.cs`

### CachedSubscriptionStatusService

Caches computed subscription status per tenant. Invalidated when `Tenant.IsVip` changes or when subscription data is updated.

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

> AWS credentials are resolved via the default credential chain (environment variables, IAM role, etc.) — not stored in appsettings.

---

## API Endpoints

### Products (`/api/products`)

| Method | Route                 | Auth                      | Returns                            |
| ------ | --------------------- | ------------------------- | ---------------------------------- |
| GET    | `/scan/{code}`        | Anonymous / Auth          | `ProductDto`                       |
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
| POST   | `/labels`             | TenantAdmin               | `byte[]` (PDF)                     |
| POST   | `/labels/zpl`         | TenantAdmin               | `string` (ZPL)                     |
| POST   | `/bulk/soft-delete`   | TenantAdmin               | `BulkDeleteResultDto`              |
| POST   | `/bulk/move-to-store` | TenantAdmin               | `BulkMoveResultDto`                |
| PATCH  | `/{id}/sold`          | TenantAdmin               | 204 No Content                     |
| PATCH  | `/{id}/available`     | TenantAdmin               | 204 No Content                     |

### Other Endpoint Groups

| Group                      | Prefix                        | Key Endpoints                                                                                                                                                                                                                                 |
| -------------------------- | ----------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Stores**                 | `/api/stores`                 | CRUD (list, create, update, delete)                                                                                                                                                                                                           |
| **Users**                  | `/api/users`                  | Register, login, profile, update, `GET /search` (autocomplete), `PATCH /language`; CRUD by admin; SuperAdmin user list                                                                                                                        |
| **Subscriptions**          | `/api/subscriptions`          | `GET /tenant/{id}`, `GET /usage/{id}`, `POST /` (create), `POST /record-payment`, `POST /update`, `POST /change-seat-count`, `POST /cancel`, `POST /undo-cancellation` — see [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md) |
| **SubscriptionPlans**      | `/api/SubscriptionPlans`      | `GET /` (list, `activeOnly?`), `POST /` (create), `PUT /{id}` (update), `POST /{id}/set-active` (SuperAdmin)                                                                                                                                  |
| **ExchangeRates**          | `/api/exchangerates`          | Rate status with provider validation                                                                                                                                                                                                          |
| **Reports**                | `/api/reports`                | Tenant report (aggregations, metal grams)                                                                                                                                                                                                     |
| **TenantCategorySettings** | `/api/tenantcategorysettings` | Get/update/remove per-tenant categories                                                                                                                                                                                                       |
| **Settings**               | `/api/settings`               | `GET /` (get all, any auth), `PUT /currency`, `PUT /public-products`, `PUT /label-defaults` (all `TenantAdminPolicy`)                                                                                                                         |
| **Admin/Dashboard**        | `/api/Dashboard`              | SuperAdmin aggregated stats                                                                                                                                                                                                                   |
| **Admin/Tenants**          | `/api/Tenants`                | `GET /` (list), `GET /search`, `PUT /{id}`, `DELETE /{id}`, `PUT /{id}/vip` (SuperAdmin)                                                                                                                                                      |
| **Admin/CacheManagement**  | `/api/CacheManagement`        | `GET /tags`, `DELETE /` (clear all), `DELETE /tags/{tag}` (SuperAdmin)                                                                                                                                                                        |
| **Admin/Impersonation**    | `/api/Impersonation`          | Impersonate/exit (SuperAdmin) — see [IMPERSONATION.md](IMPERSONATION.md)                                                                                                                                                                      |
| **Admin/ShortCodes**       | `/api/ShortCodes`             | `POST /encode`, `POST /decode` utilities (SuperAdmin)                                                                                                                                                                                         |
| **InventoryStocks**        | `/api/inventorystocks`        | RFID and QR inventory scan sessions — see [INVENTORY-SCAN.md](INVENTORY-SCAN.md)                                                                                                                                                              |
| **Identity**               | `/api/users/identity/*`       | Login, refresh, register, password reset (ASP.NET Core Identity API endpoints, subgroup of Users)                                                                                                                                             |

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
│   ├── api/            → NSwag-generated API client (DO NOT edit manually)
│   ├── auth/           → AuthService, ImpersonationService, guards
│   ├── state/          → SessionStore, SubscriptionStore, NavigationStore
│   ├── ui/             → ErrorStore, TableState, BusyStore
│   ├── i18n/           → LanguageService, interceptor, PrimeNG locales
│   ├── layout/         → AppShell, menu items
│   ├── services/       → ToastHelper, ConfirmDialogHelper, ThemeService
│   └── data/           → LookupDataService (categories, karats, stores)
├── features/
│   ├── products/       → ProductList, ProductFormDialog, ProductDetail, ProductTrash, ProductMoveDialog, MarkAsSoldDialog, Kiosk
│   ├── inventory/      → InventoryScanList, InventoryScanReport, QrScanStart, QrScan
│   ├── auth/           → Login, Register
│   ├── admin/          → UserManagement, Subscription, Reports, TenantCategorySettings, TenantSettings
│   ├── platform/       → TenantManagement, PlatformUsers, Cache, ShortCodes, Dashboard
│   ├── user-profile/   → Profile settings
│   ├── landing/        → Public marketing page
│   └── home/           → Dashboard/home
├── shared/
│   ├── ui/             → PageHeader, DialogHeader, SummaryCard, ChartCard
│   ├── components/     → FieldErrors, ExchangeRateBar, TenantAutocomplete
│   ├── pipes/          → AppCurrencyPipe
│   ├── directives/     → InputNumberLocaleDirective
│   └── validators/     → Custom form validators
└── services/           → CameraService, ImageUtils
```

### Key Patterns

| Pattern                 | Implementation                             |
| ----------------------- | ------------------------------------------ |
| Standalone components   | No NgModules                               |
| Signal-based reactivity | `signal()`, `computed()`, `linkedSignal()` |
| Functional DI           | `inject()` over constructor injection      |
| Template separation     | `templateUrl: './component.html'`          |
| Reactive data fetching  | `rxResource` for data loading              |
| Translation             | `injectT()` → `t('key')` in templates      |

> For i18n setup, language detection, `injectT()` internals, and backend localization pipeline, see [I18N-GUIDE.md](I18N-GUIDE.md).

> For design tokens, component patterns, page layout, error/empty state standards, and styling conventions, see [DESIGN-SYSTEM.md](DESIGN-SYSTEM.md).

> For cross-tab authentication sync (`BroadcastChannel` API, login/logout/impersonation propagation), see [CROSS-TAB-AUTH-SYNC.md](CROSS-TAB-AUTH-SYNC.md).

> For PWA setup (manifest-only approach, icon set, why Service Worker is not used), see [PWA-SETUP.md](PWA-SETUP.md).

### Routes

```
/                    → redirect to /home
/login               → [guestGuard] Login
/register            → [guestGuard] Register
/landing             → Public landing page
/product/:shortCode  → ProductDetail (public QR view)
/p/:shortCode        → redirect to /product/:shortCode
/kiosk               → [authGuard] KioskComponent (no AppShell)

[authGuard] AppShellComponent:
  /home              → Home
  /profile           → UserProfile
  /payment           → SubscriptionPayment
  /products          → ProductList
  /products/trash    → ProductTrash
  /inventory         → InventoryScanList (RFID + QR scan history)
  /inventory/:id     → InventoryScanReport (summary cards, products table, Join/Cancel panel for open QR)
  /inventory/qr-scan-start → QrScanStart (store selector → start new QR session)
  /inventory/qr-scan/:id   → QrScan (live scanning: progress bar, participants, SSE push)

  [adminGuard] /admin/...
    /users                    → UserManagement
    /subscription             → SubscriptionReports
    /tenant-category-settings → TenantCategorySettings
    /reports                  → Reports
    /settings                 → TenantSettings (currency, public products, label defaults, ZPL template)

  [superAdminGuard] /platform/...
    /tenants         → TenantManagement
    /users           → PlatformUserManagement
    /cache           → CacheManagement
    /shortcodes      → ShortcodeUtility
    /dashboard       → Dashboard
```

### State Management

| Store               | Scope     | Key Fields                                                     |
| ------------------- | --------- | -------------------------------------------------------------- |
| `SessionStore`      | Global    | User profile, roles, isImpersonating, isAuthenticated          |
| `SubscriptionStore` | Global    | Status, accessLevel (Full/ReadOnly/PaymentOnly), daysRemaining |
| `NavigationStore`   | Global    | Mobile/desktop breakpoint, sidebar/drawer state, compact mode  |
| `BusyStore`         | Global    | Loading/spinner state for async operations                     |
| `ErrorStore`        | Page      | Error parsing from ProblemDetails                              |
| `TableState<T>`     | Per-table | Pagination, sorting, filtering (reusable provider)             |

### API Integration

Backend OpenAPI spec is the source of truth. After backend changes:

```powershell
# Terminal 1 — keep running
cd src/backend/Api && dotnet run

# Terminal 2 — regenerate client
cd src/angular && npm run nswag
```

> **Never edit** `src/angular/src/app/core/api/api-client.ts` — it is regenerated by NSwag.

> For NSwag configuration, client architecture (13 generated services, tag → client mapping, operation naming), see [NSWAG-CONFIG-AUDIT.md](NSWAG-CONFIG-AUDIT.md).

---

## Pricing System

> Full reference: [FIXED-PRICE-PRICING-MODE.md](FIXED-PRICE-PRICING-MODE.md)

Every product has a `PricingMode` that determines how its price is calculated:

| Mode        | Formula                                                                  |
| ----------- | ------------------------------------------------------------------------ |
| `GramBased` | `(Workmanship + Fineness) × NetWeight × MetalRate × (1 + ProfitMargin%)` |
| `FixedCost` | `FixedCost × ConversionRate × (1 + ProfitMargin%)`                       |

`GetProductsQuery` builds EF-translatable CASE/WHEN expressions to sort by price in SQL before pagination. `ScanProductQuery` nulls `ProfitMargin`, `Workmanship`, `FixedCost`, and `MetalRateProvider`, and sets `FixedCostCurrency` to `None`, for non-owner callers.

See [FIXED-PRICE-PRICING-MODE.md](FIXED-PRICE-PRICING-MODE.md) for full domain model, enum values, karat-to-fineness constants, validator rules, and mode-transition logic.

---

## Image Management (S3)

### Upload Pipeline

1. Validate format via magic bytes (JPEG, PNG, WebP only)
2. Validate resolution (min/max constraints)
3. Strip all metadata (EXIF, XMP, ICC, IPTC)
4. Resize in parallel → 4 variants: **small** (100px), **medium** (400px), **large** (800px), **original**
5. Convert to JPEG
6. Upload to S3

### S3 Key Pattern

```
{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp
```

Prefix is configured via `AWS:S3:ImageKeyPrefix` in appsettings (default: `product-images`; override per environment, e.g. `product-images-test` in Development).

### Image Access

- Images served via **CloudFront Signed URLs** (daily-snap expiry: midnight UTC next day); see [CLOUDFRONT-SIGNED-URLS.md](CLOUDFRONT-SIGNED-URLS.md).

> For CloudFront signed URL architecture (CDN, private bucket via OAC, key rotation, deterministic daily-snap expiry), see [CLOUDFRONT-SIGNED-URLS.md](CLOUDFRONT-SIGNED-URLS.md).

### Image Ordering (Update Flow)

1. Parse `ImageOrder` array (mixed `"existing:{id}"` and `"new:{index}"` references)
2. Delete removed images from S3 **first** (prevents exceeding max count)
3. Upload new images in parallel
4. Apply final ordering via `ImageOrderParser.Parse()`
5. Commit in single transaction

### Orphaned Image Cleanup

`OrphanedS3Image` entity tracks S3 deletions that failed. These records serve as an audit trail and retry queue.

---

## Label Generation

### Label Formats

**Bone** (default):

```
[Face₁ 30mm | Neck 10mm | Face₂ 30mm] — 70mm × 10mm total
```

- **Neck** wraps around the jewelry wire
- **Face₁ / Face₂** display product info + QR code

**Flag**:

```
[Flag body with fold-over design] — 94mm × 14mm total
```

- Alternative format for flagged/hanging labels

### Generation Pipeline

1. QR codes generated in parallel via `QRCodeService`
2. PDF rendered via `QuestPDF` using `LabelDocumentFactory`
3. Returns binary PDF response

### PDF Endpoint

`POST /api/products/labels` — accepts product IDs + `LabelType` (Bone/Flag) + optional `LabelSheetSize`.

### ZPL Endpoint (Zebra RFID Printers)

`POST /api/products/labels/zpl` — returns a ZPL batch string for Zebra direct printing (e.g. ZD621R).

- Rendered by `IZplLabelRenderer` / `ZplLabelRenderer`
- Template: tenant's `LabelZplTemplate` from `TenantSettings`, falling back to embedded ZD621R template
- Placeholders: `{PRODUCT_CODE}`, `{KARAT}`, `{WEIGHT}`, `{BRAND}`, `{QR_DATA}`, `{EPC}`, `{PRINT_COUNT}`
- EPC values generated by `EpcGenerator` for RFID encoding
- Response content-type: `application/zpl`

See [ZPL.md](ZPL.md) for full template documentation, hardware integration, and EPC format.

### Sheet Mode

`LabelSheetSize`: `None` (single label strip), `A4`, `A5`, `Letter` — multiple labels per page.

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

### Trash Behavior

- **Delete** (`State=Deleted`, `TrashedAt=now`): Product enters trash but `IsDeleted` stays false
- **Restore**: Within 30 days → `State=Draft`, `TrashedAt` cleared
- **Permanent delete**: Hard delete + S3 image cleanup
- **Empty trash**: Bulk permanent delete for all tenant trash items
- **Auto-cleanup**: Products past 30-day retention show `CanRestore=false`

### Image Cleanup Orchestration

`ImageCleanupOrchestrator` handles S3 deletions with failure queuing. DB transaction commits **first**, S3 deletion happens **after**, ensuring data consistency.

---

## Public Product Access

### Scan Endpoint

`GET /api/products/scan/{code}` — accepts either a **ShortCode** (Sqids-encoded `tenantId+productId`, used for QR codes) or a **CustomBarcode** (store-assigned alphanumeric barcode). The handler tries ShortCode first; if `TryDecode` fails it falls back to CustomBarcode lookup within the authenticated tenant.

### Visibility Rules

A product is publicly accessible to **anonymous** visitors when **all** of:

1. `Product.IsPublic == true`
2. `Tenant.Settings.AllowPublicProducts == true` (checked via `TenantSettings`)
3. `Product.State` is **Active** or **Sold**

**Owners** (same TenantId) and **SuperAdmin** can always access their own products regardless of visibility flags. They receive `AccessWarnings` for:

- Draft status (not yet published)
- Not public (`IsPublic = false`)
- Tenant disabled public access

`AccessWarnings` is populated for both ShortCode and CustomBarcode scan paths.

### Query Behavior

`ScanProductQuery` uses `IgnoreQueryFilters(["TenantFilter"])` for the ShortCode path (cross-tenant public access). The CustomBarcode path requires authentication and relies on the standard tenant query filter.

---

## Multi-Tenancy & Data Isolation

### EF Core Query Filters

Two named query filters auto-applied to all queries:

```
SoftDelete:    WHERE IsDeleted = false
TenantFilter:  WHERE (CurrentTenantId IS NULL) OR (TenantId = CurrentTenantId)
```

**SuperAdmin bypass**: When `ICurrentUser.TenantId` is null, the **TenantFilter** is effectively disabled (the `IS NULL` clause passes). The **SoftDelete** filter remains active regardless.

> **Security note**: Any mutation endpoint accessible to SuperAdmin that relies solely on the TenantFilter will operate across all tenants unless the handler explicitly guards with a TenantId check. Cross-tenant queries like `ScanProductQuery` (ShortCode path) selectively disable TenantFilter via `IgnoreQueryFilters(["TenantFilter"])` while keeping SoftDelete active.

### Interceptors

| Interceptor                  | Purpose                                            |
| ---------------------------- | -------------------------------------------------- |
| `AuditableEntityInterceptor` | Auto-sets Created/Modified timestamps and user IDs |
| `SoftDeleteInterceptor`      | Converts deletes to soft deletes                   |
| `TenantEntityInterceptor`    | Auto-sets `TenantId` on insert from CurrentUser    |

### Cache Isolation

> For tenant cache key isolation semantics and the full tag registry, see [Caching Strategy](#caching-strategy) and [CACHE-SYSTEM.md](CACHE-SYSTEM.md).

---

## Authentication & Security

> Full reference: [COOKIE-AUTH-MIGRATION.md](COOKIE-AUTH-MIGRATION.md)

KuyumSmart uses **HttpOnly cookie-based authentication** (ASP.NET Core Identity, `?useCookies=true`). The cookie `.KuyumSmart.Auth` has a 7-day sliding expiration — active users are never forced to re-login. SecurityStamp is revalidated every 5 minutes, so password and role changes propagate to all sessions within that window.

**Authorization policies:**

| Policy                          | Required Role             |
| ------------------------------- | ------------------------- |
| `SuperAdminPolicy`              | SuperAdmin                |
| `TenantAdminPolicy`             | TenantAdmin               |
| `TenantAdminOrSuperAdminPolicy` | TenantAdmin or SuperAdmin |

CSRF is mitigated via `SameSite=Lax` cookies + CORS origin validation (`DisableAntiforgery()` on `[FromForm]` endpoints).

See [COOKIE-AUTH-MIGRATION.md](COOKIE-AUTH-MIGRATION.md) for full cookie configuration, SecurityStamp internals, claim structure, and dev/prod `SameSite` differences.

---

## Impersonation

> Full reference: [IMPERSONATION.md](IMPERSONATION.md)

SuperAdmin can temporarily authenticate as any tenant user for support/debugging. `POST /api/Impersonation/{userId}` sets the impersonated user's auth cookie with an `impersonator_id` claim. The frontend shows a yellow warning banner when `isImpersonating=true`. Exit via `POST /api/Impersonation/exit` restores the original SuperAdmin session.

See [IMPERSONATION.md](IMPERSONATION.md) for the full session lifecycle diagram, SecurityStamp claim preservation, security constraints, cross-tab sync behavior, and API reference.

---

## Caching Strategy

> Full reference: [CACHE-SYSTEM.md](CACHE-SYSTEM.md)

HybridCache with L1 (in-memory, 10 min) + L2 (distributed, 30 min). Queries that implement `ICacheableQuery` are cached by `CachingBehaviour`; commands that implement `ICacheInvalidating` trigger tag-based invalidation via `CacheInvalidationBehaviour` on success. Tenant-scoped cache keys are automatically prefixed `"t:{tenantId}:"` (applied to both key names and tag names) — preventing cross-tenant cache leakage.

See [CACHE-SYSTEM.md](CACHE-SYSTEM.md) for the full tag registry, per-query TTL table, entity-to-tag invalidation mapping, tenant isolation semantics, and known cache coherency gaps.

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

### User Secrets

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<conn-string>" --project src/backend/Api/Api.csproj
```

### NSwag Client Regeneration

Run in **separate terminals** — `npm run nswag` in the same terminal as `dotnet run` kills the backend.

```powershell
# Terminal 1
cd src/backend/Api && dotnet run

# Terminal 2
cd src/angular && npm run nswag
```

### Request Pipeline

```
HTTPS Redirection → CORS → Static Files → Authentication → Subscription Middleware → Authorization → Endpoint Mapping → Fallback (index.html)
```

---

## Future Considerations

### Image & Storage

- **BlurHash Placeholders**: Generate BlurHash for images during upload for progressive loading UX
- **WebP Optimization**: Serve WebP variants alongside JPEG for modern browsers
- **Automatic Trash Cleanup**: Background job (HostedService/Hangfire) to auto-delete products past 30-day retention

### Labels & Printing

- **Label Designer**: Custom label template editor for tenants (visual ZPL template builder)
- **DYMO Direct Printer Integration**: DYMO label printer protocol support (DPL) — Zebra/ZPL is already implemented

### Product Features

- **Bulk Import/Export**: CSV/Excel product import with validation
- **Product History Timeline**: Audit log showing all state transitions
- **AI-Enhanced Images**: Background replacement, alternate angle generation
- **Social Media Publishing**: Facebook, Instagram, X integration for product marketing

### Platform

- **Demo Data Generation**: Automated trial tenant setup with sample products
- **Tenant Logo Upload**: S3-based tenant branding
- **User Profile Photos**: S3-based profile images
- **Rate Limiting**: Per-IP rate limiting on anonymous endpoints (not currently implemented — the public `/scan/{code}` ShortCode path is unthrottled)
- **Email Service**: SMTP integration for email confirmation, password reset, notifications
- **Impersonation Audit Log**: Persistent `ImpersonationLog` table for compliance (SOC 2, GDPR)
- **CloudWatch/Application Insights**: Enhanced observability for S3 operations and rate provider health
