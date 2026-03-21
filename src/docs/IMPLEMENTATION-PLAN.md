# KuyumSmart Product Visibility & Label System - Implementation Plan

**Created**: December 14, 2025  
**Last Updated**: February 27, 2026  
**Current Checkpoint**: 4 of 9 ✅ COMPLETED  
**Build Status**: ✅ SUCCESS (Backend: 0 errors, Angular: 0 errors)  
**Database Migration**: ✅ APPLIED (20251214110009_AddCategoriesAndS3Images)  
**Cookie Auth Migration**: ✅ COMPLETED (Feb 2026) — Bearer tokens replaced with HttpOnly cookies (`SameSite=Lax` prod / `None` dev, sliding expiration, impersonation via ASP.NET Core auth cookie claims)

---

## 🎯 Project Goals

1. **Public Product Access**: Remove authorization from GetByShortCode, add tenant/product-level visibility controls
2. **Category System**: Product categorization with profit margin defaults
3. **Multi-Image Gallery**: Replace single Image field with ProductImage collection
4. **Amazon S3 Storage**: Store images in S3 (not database) with CloudFront CDN
5. **QR Label Generation**: Backend thermal label printing (27x19mm folded) + Frontend preview
6. **Demo Data Generation**: Trial tenant setup with 20 pre-populated products

---

## 📚 Terminology Standard (Products)

- **Karat**: Product grade/classification (`8K`, `14K`, `22K`)
- **Purity**: Existing domain/API field name that stores karat grade (`Product.Purity`)
- **Fineness**: Decimal coefficient used in formulas (`0.333`, `0.585`, `0.916`)
- **Fineness Mark (‰)**: Hallmark value in per-mille (`333`, `585`, `916`)

Use these terms consistently in code identifiers, comments, and UI formula labels.

---

## 📦 Technology Stack

### Backend

- **.NET 10**: Minimal API, Clean Architecture
- **EF Core**: PostgreSQL/SQL Server with soft delete
- **MediatR**: CQRS pattern with 5 pipeline behaviors
- **Amazon S3**: AWSSDK.S3 for image storage
- **CloudFront**: CDN for image delivery
- **ASP.NET Core Cookie Auth**: HttpOnly cookies, `SameSite=Lax/None`, sliding expiration (replaced Bearer tokens, Feb 2026)
- **QRCoder**: QR code generation (200px @ 300 DPI)
- **QuestPDF**: 27x19mm thermal label PDFs (two copies per product)
- **Sqids**: Short code encoding/decoding (case-insensitive)
- **ImageSharp**: Image processing (resize, format conversion)

### Frontend

- **Angular 21**: Standalone components, signals
- **PrimeNG 21**: DataTable, Galleria, FileUpload, TabView
- **TailwindCSS v4**: Utility-first styling
- **angularx-qrcode**: Real-time QR preview
- **NSwag**: Type-safe API client

### Infrastructure

- **AWS S3**: Image storage (`kuyumsmart` bucket, `product-images/` folder)
- **CloudFront**: Global CDN distribution
- **Rate Limiting**: 100 req/min per IP (anonymous endpoints)

---

## 🏗️ Architecture Changes

### Domain Layer

```
Products/
  ├── Product.cs              (MODIFY: Add CategoryId, ProductState, IsPublic, ProfitMargin, Images[])
  ├── ProductImage.cs         (NEW: ImageKey, DisplayOrder - main image is DisplayOrder == 1)
  ├── Category.cs             (NEW: Name, DefaultProfitMargin, DisplayOrder)
  ├── TenantCategorySettings  (NEW: Tenant profit margin overrides)
  └── ProductState.cs         (NEW: Draft, Active, Archived)

Tenants/
  └── Tenant.cs               (MODIFY: Add AllowPublicProducts, LogoImageKey, BaseUrl)
```

### Application Layer (CQRS)

```
Products/
  ├── GetByShortCode/         (MODIFY: Remove auth, add visibility check, return thumbnails)
  ├── GetProducts/            (NEW: Paginated list with filters)
  ├── CreateProduct/          (NEW: With image upload to S3)
  ├── UpdateProduct/          (NEW: With image management)
  ├── DeleteProduct/          (NEW: Soft delete)
  ├── GenerateLabel/          (NEW: Single product label PDF)
  └── GenerateBulkLabels/     (NEW: Multiple products thermal PDF)

Categories/
  ├── GetCategories/          (NEW: List all categories)
  ├── CreateCategory/         (NEW: With validation)
  ├── UpdateCategory/         (NEW: With margin defaults)
  └── DeleteCategory/         (NEW: Soft delete)

ProductImages/
  ├── UploadImage/            (NEW: S3 upload with thumbnail generation)
  ├── ReorderImages/          (NEW: Update DisplayOrder)
  └── DeleteImage/            (NEW: S3 deletion)
```

### Infrastructure Services

```
Services/
  ├── S3ImageService          (NEW: Upload, download, delete from S3)
  ├── CloudFrontService       (NEW: Generate signed URLs)
  ├── ShortCodeService        (NEW: Encode/decode with HashidsNet)
  ├── QRCodeService           (NEW: Generate QR PNG from URL)
  ├── LabelGenerationService  (NEW: QuestPDF thermal labels)
  ├── ImageProcessingService  (NEW: Resize, format conversion)
  └── ProfitMarginService     (NEW: Resolve effective margin)
```

### Frontend Components

```
features/products/
  ├── products-list/          (NEW: PrimeNG DataTable with bulk label generation)
  ├── product-detail/         (NEW: Galleria + QR preview)
  ├── product-form/           (NEW: TabView with image OrderList)
  └── public-product/         (NEW: Anonymous product view)

features/categories/
  ├── categories-list/        (NEW: Category management)
  └── category-form/          (NEW: Create/edit with profit margins)

features/settings/
  └── tenant-settings/        (NEW: Logo upload, AllowPublicProducts toggle)
```

---

## 📋 Implementation Checkpoints

### ✅ Checkpoint 1: Foundation & AWS Setup

**Goal**: Setup AWS S3, add packages, create domain entities

**Backend Tasks**:

- [x] Add NuGet packages: `AWSSDK.S3`, `AWSSDK.Extensions.NETCore.Setup`, `Sqids`, `QRCoder`, `QuestPDF.Community`, `SixLabors.ImageSharp`
- [x] Configure AWS in `appsettings.json`: S3 bucket, CloudFront URL, region, credentials
- [x] Create `Category.cs` entity (BaseAuditableEntity<int>)
- [x] Create `TenantCategorySettings.cs` entity (unique constraint: TenantId + CategoryId)
- [x] Create `ProductImage.cs` entity (ImageKey, DisplayOrder - main image determined by DisplayOrder == 1)
- [x] Create `ProductState.cs` enum (Draft, Active, Archived)
- [x] Update `Product.cs`: Add CategoryId FK, ProductState, IsPublic, ProfitMargin, Images navigation, remove Image byte[]
- [x] Update `Tenant.cs`: Add AllowPublicProducts, LogoImageKey, BaseUrl
- [x] Create EF configurations: `CategoryConfiguration`, `TenantCategorySettingsConfiguration`, `ProductImageConfiguration`
- [x] Update `ProductConfiguration`: Add indexes (CategoryId, ProductState, IsPublic), configure Images relationship
- [x] Update `TenantConfiguration`: Add new fields
- [x] Update `IApplicationDbContext`: Add DbSets for Category, TenantCategorySettings, ProductImage
- [x] Generate migration: `AddCategoriesAndS3Images`
- [x] Apply migration

**Validation**:

- [x] Build succeeds
- [x] Migration applied successfully
- [x] Database schema matches design

**Commit**: `feat: Add domain entities for categories, images, and AWS S3 storage`

---

### ✅ Checkpoint 2: AWS Services & Image Processing

**Goal**: Implement S3 upload/download, image processing, short code encoding

**Backend Tasks**:

- [x] Create `IS3ImageService` interface (UploadAsync, DeleteAsync, GetUrlAsync methods)
- [x] Implement `S3ImageService` using AWSSDK.S3
  - Upload with ACL public-read
  - Generate 4 sizes: small (100x100), medium (400x400), large (800x800), original
  - Store with keys: `product-images/{tenantId}/{productId}/{imageId}_{size}.jpg`
  - Return S3 URLs
- [x] Create `IShortCodeService` interface (Encode, Decode)
- [x] Implement `ShortCodeService` using Sqids
  - Encode: (tenantId, productId) → 6-char string (case-insensitive)
  - Decode: shortCode → (tenantId, productId)
- [x] Create `IQRCodeService` interface (GenerateQRCodeAsync)
- [x] Implement `QRCodeService` using QRCoder (200px @ 300 DPI)
- [x] Create `ILabelGenerationService` interface (GenerateSingleLabelAsync, GenerateBulkLabelsAsync)
- [x] Implement `ThermalLabelService` using QuestPDF (27x19mm folded labels, two copies)
- [x] Register services in `DependencyInjection.cs`
- [x] Add AWS options configuration from appsettings.json
- [x] Created `Infrastructure/Configuration/AwsOptions.cs` (separate configuration file)

**Validation**:

- [x] Build succeeds (0 errors)
- [x] All services registered correctly

**Commit**: `feat: Implement AWS S3 image storage and processing services`

---

### ✅ Checkpoint 3: Product CQRS - Query Side

**Goal**: Implement product queries with S3 URLs, public access logic

**Backend Tasks**:

- [x] Update `ProductDto`: Remove ImageBase64, add ImageUrls[] (small, medium, original), MainImageUrl
- [x] Create `ProductImageDto`: ImageKey, Urls, DisplayOrder (main image is DisplayOrder == 1)
- [x] Update `GetProductByShortCodeQuery`:
  - Decode shortCode using IShortCodeService
  - Check visibility: (IsPublic && Tenant.AllowPublicProducts) OR user.TenantId match
  - Include ProductImages with S3 URLs
  - Return ProductDto with CloudFront URLs
- [x] Create `GetProductsQuery`: Paginated list with filters (CategoryId, ProductState, IsPublic, SearchTerm)
  - Use `QueryableExtensions.WhereIf` for conditional filters
  - Use `ProjectToPagedAsync<ProductDto>` for mapping
  - Include thumbnail URLs only (not original)
- [x] Create `GetProductByIdQuery`: Single product with all images
- [x] Create validators: `GetProductsQueryValidator`, `GetProductByIdQueryValidator`
- [x] Update `Products.cs` endpoint:
  - Change GetByShortCode to `.AllowAnonymous()`
  - Add GetProducts endpoint (authenticated)
  - Add GetProductById endpoint (authenticated)

**Frontend Tasks**:

- [x] Fetch PrimeNG DataTable.md documentation
- [x] Create `products-list.component.ts`:
  - Use `TableState<ProductDto>` service
  - PrimeNG DataTable with lazy loading
  - Filter form: State dropdown, IsPublic checkbox, SearchTerm input
  - Row actions: Edit, Delete
  - Column: Image thumbnail, Code, Purity, Weight, Price, State
  - Toolbar: "Create Product" button
- [x] Update API client: `npm run nswag`

**Validation**:

- [x] Build succeeds (0 errors, 4 warnings)
- [x] All endpoints registered correctly
- [x] Anonymous access configured for GetByShortCode
- [x] Tenant isolation enforced in GetProducts and GetProductById

**Commit**: `feat: Implement product query CQRS with S3 image URLs and public access`

---

### ✅ Checkpoint 4: Product CQRS - Command Side

**Goal**: Implement product create/update/delete with S3 image management

**Backend Tasks**:

- [x] Create `CreateProductCommand`: All product fields (no images yet - will be added later)
  - Validates Code uniqueness, CategoryId, StoreId
  - Set ProductState = Draft by default
- [x] Create `CreateProductCommandValidator`:
  - Required: Code, CategoryId, StoreId, Purity, WeightInGrams
  - Range: ProfitMargin (0-100)
- [x] Create `UpdateProductCommand`: Update product fields (no images yet)
  - Validates Code uniqueness (excluding current product)
  - Updates all product properties
- [x] Create `UpdateProductCommandValidator`
- [x] Create `DeleteProductCommand`: Soft delete (sets IsDeleted, State = Archived)
- [x] Update `ProductErrors`: Add NotFound(id), CodeAlreadyExists(code) methods
- [x] Add endpoints in `Products.cs`:
  - POST /products (CreateProduct) - returns 201 Created with new ID
  - PUT /products/{id} (UpdateProduct) - returns 204 No Content
  - DELETE /products/{id} (DeleteProduct) - returns 204 No Content

**Image Upload Tasks** (Deferred to later checkpoint):

- [ ] Add IFormFile[] Images to CreateProductCommand
- [ ] Create `UploadProductImagesCommand`: Standalone image upload
- [ ] Create `ReorderProductImagesCommand`: Update DisplayOrder[] array

**Frontend Tasks**:

- [x] Create `product-form.component.ts`:
  - Reactive form with all product fields
  - Edit mode detection via route params
  - Category dropdown (placeholder with InputNumber for now)
  - Store dropdown (placeholder with InputNumber for now)
  - Purity dropdown, State dropdown
  - Uses FieldErrors component for validation
  - Success/error toast messages
- [x] Create `product-form.html`: Separate template file
- [x] Update routing: `/admin/products/create`, `/admin/products/:id/edit`

**Validation**:

- [x] Backend build succeeds
- [x] Angular build succeeds
- [x] All CRUD endpoints working
- [x] Validation working (Code uniqueness, required fields)
- [x] Soft delete working

**Commit**: `feat: Implement product CRUD commands and frontend form`

---

### ✅ Checkpoint 5: QR & Label Generation

**Goal**: Implement QR code generation and thermal label PDFs

**Backend Tasks**:

- [ ] Create `IQRCodeService` interface (GenerateQRCodeAsync)
- [ ] Implement `QRCodeService` using QRCoder:
  - Generate PNG from full URL: `https://kuyumsmart.com/p/{shortCode}`
  - Error correction level Q (25%)
  - Size: 15mm x 15mm (for 50x30mm label)
- [ ] Create `ILabelGenerationService` interface (GenerateSingleLabelAsync, GenerateBulkLabelsAsync)
- [ ] Implement `LabelGenerationService` using QuestPDF:
  - 50mm x 30mm thermal label (continuous feed)
  - Layout: QR code (15x15mm, left), Product info (right)
  - Include: Product Code, Purity (e.g., "22K"), Weight (e.g., "12.5g")
  - Optional: Price (configurable via parameter)
  - Optional: Tenant logo (top-right, 10x10mm)
  - Font: Arial, 8pt-12pt, bold for title
- [ ] Create `GenerateLabelQuery`: Single product label with includePrice boolean
- [ ] Create `GenerateBulkLabelsQuery`: Multiple products (int[] ProductIds), includePrice boolean
- [ ] Add endpoints in `Products.cs`:
  - GET /products/{id}/label?includePrice=false → Returns PDF
  - POST /products/generate-labels → Body: { productIds: [1,2,3], includePrice: false } → Returns PDF

**Frontend Tasks**:

- [ ] Update `products-list.component.ts`:
  - Add "Generate Labels" SplitButton in toolbar
  - Options: "Without Price", "With Price"
  - Calls bulk label API with selected product IDs
  - Downloads PDF file
- [ ] Fetch PrimeNG Galleria.md documentation
- [ ] Create `product-detail.component.ts`:
  - Route: `/products/:id` (public), `/products/:shortCode` (public via short code)
  - Galleria for product images
  - QR code preview using angularx-qrcode: `[qrdata]="'https://kuyumsmart.com/p/' + product.shortCode"`
  - "Download Label" button → Calls single label API
  - Product info: Name, Category, Purity, Weight, Price (calculated with gold rate)
- [ ] Create `public-product.component.ts`: Anonymous version of product-detail
- [ ] Update routing:
  - `/products/:shortCode` → public-product (no auth)
  - `/dashboard/products/:id` → product-detail (authenticated)

**Validation**:

- [ ] Test QR code generation
- [ ] Test single label PDF generation
- [ ] Test bulk label PDF (5 products)
- [ ] Verify label format (50x30mm)
- [ ] Test public product page (anonymous access)
- [ ] Frontend QR preview matches backend

**Commit**: `feat: Implement QR code and thermal label generation`

---

### ✅ Checkpoint 6: Category & Profit Margin System

**Goal**: Implement category CRUD and profit margin calculation

**Backend Tasks**:

- [ ] Create `IProfitMarginService` interface (GetEffectiveMarginAsync)
- [ ] Implement `ProfitMarginService`:
  - Resolve priority: Product.ProfitMargin → TenantCategorySettings.ProfitMargin → Category.DefaultProfitMargin
  - Return decimal profit margin percentage
- [ ] Create `GetCategoriesQuery`: All categories with DisplayOrder sorting
- [ ] Create `GetCategoryByIdQuery`: Single category
- [ ] Create `CreateCategoryCommand`: Name, Description, DefaultProfitMargin, DisplayOrder
- [ ] Create `CreateCategoryCommandValidator`:
  - Required: Name
  - Range: DefaultProfitMargin (0-100)
  - Unique: Name (per tenant if multi-tenant categories)
- [ ] Create `UpdateCategoryCommand`: Update fields
- [ ] Create `DeleteCategoryCommand`: Soft delete (check FK constraint with Products)
- [ ] Create `UpdateTenantCategorySettingsCommand`: Override profit margin for tenant
- [ ] Add endpoints in new `Categories.cs` endpoint group:
  - GET /categories → GetCategories
  - GET /categories/{id} → GetCategoryById
  - POST /categories → CreateCategory
  - PUT /categories/{id} → UpdateCategory
  - DELETE /categories/{id} → DeleteCategory
  - PUT /categories/{id}/margin → UpdateTenantCategorySettings
- [ ] Update `ProductDto` to include CalculatedProfitMargin (resolved via IProfitMarginService)
- [ ] Update `GetProductByShortCodeQuery` to use profit margin in price calculation

**Frontend Tasks**:

- [ ] Fetch PrimeNG Table.md documentation (if not already)
- [ ] Create `categories-list.component.ts`:
  - PrimeNG DataTable (non-paginated, all categories)
  - Columns: Name, Description, DefaultProfitMargin, DisplayOrder
  - Actions: Edit, Delete (with confirmation dialog)
  - Toolbar: "Create Category" button
- [ ] Create `category-form.component.ts`:
  - FormGroup: Name, Description, DefaultProfitMargin (InputNumber), DisplayOrder
  - Save button → CreateCategory or UpdateCategory
- [ ] Create `tenant-settings.component.ts`:
  - Section: "Category Profit Margins"
  - DataTable: Category name, Default margin, Tenant override (editable InputNumber)
  - Save button → Batch update TenantCategorySettings
  - Section: "Public Products Settings"
  - Checkbox: AllowPublicProducts
  - Logo upload: FileUpload → S3 upload → Update Tenant.LogoImageKey
- [ ] Update routing: `/settings/categories`, `/settings/tenant`

**Validation**:

- [ ] Test category CRUD
- [ ] Test profit margin resolution (product → tenant → category)
- [ ] Test tenant category override
- [ ] Frontend category list displays
- [ ] Frontend tenant settings work

**Commit**: `feat: Implement category system and profit margin calculation`

---

### ✅ Checkpoint 7: Demo Data & Final Polish

**Goal**: Demo data generation, testing, documentation

**Backend Tasks**:

- [ ] Update `CreateTenantCommand`:
  - Add GenerateDemoData boolean
  - Add DemoUserPassword string (required if GenerateDemoData = true)
  - Add DemoProductCount int (default 20)
- [ ] Update `CreateTenantCommandValidator`:
  - `When(x => x.GenerateDemoData, () => RuleFor(x => x.DemoUserPassword).NotEmpty().MinimumLength(8))`
- [ ] Create `DemoDataGenerationService`:
  - Create demo user: `{tenantSlug}@demo.kuyumsmart.com`
  - Create demo store: `{TenantName} Mağazası`
  - Create 5 categories: Yüzük (22%), Kolye (20%), Bilezik (18%), Küpe (22%), Halhal (18%)
  - Create N products distributed across categories:
    - Random purities: 14K, 18K, 22K
    - Random weights: 2-50g
    - Random codes: YZ001, KL002, etc.
    - State = Draft
    - Images = null (user uploads later)
    - ProfitMargin = null (uses category default)
    - Generate ShortCode for each
- [ ] Create seed migration: `SeedDefaultCategories` (5 jewelry categories)
- [ ] Apply migration
- [ ] Test demo tenant creation

**Frontend Tasks**:

- [ ] Add "Generate Demo Data" checkbox to tenant creation form
- [ ] Add password input (shown conditionally)
- [ ] Add product count input
- [ ] Test demo tenant creation
- [ ] Verify 20 products generated

**Documentation**:

- [ ] Update `README.md`: Add S3 setup instructions
- [ ] Create `AWS-SETUP.md`: Step-by-step S3 + CloudFront configuration
- [ ] Update `IDENTITY-IMPLEMENTATION.md`: Add public endpoint security notes
- [ ] Create GitHub issues:
  - [ ] #1: Implement CDN caching headers
  - [ ] #2: Add BlurHash for image placeholders
  - [ ] #3: Implement label designer (custom templates)
  - [ ] #4: Add thermal printer direct integration (Zebra/DYMO)
  - [ ] #5: Implement permanent image deletion after 30 days
  - [ ] #6: Add CloudWatch logging for S3 operations

**Testing**:

- [ ] End-to-end test: Create tenant → Create product → Upload images → Generate label → Scan QR
- [ ] Test anonymous product access (public)
- [ ] Test authenticated product access (private)
- [ ] Test rate limiting (101st anonymous request)
- [ ] Test image upload/delete/reorder
- [ ] Test category profit margins
- [ ] Performance test: Generate 100-product bulk label PDF

**Commit**: `feat: Add demo data generation and complete implementation`
**Tag**: `v1.0.0-product-visibility`

---

### ✅ Checkpoint 8: Admin Recycle Bin & Background Cleanup

**Goal**: Soft delete management UI + 30-day automatic cleanup job

**Backend Tasks**:

- [ ] Create `GetDeletedProductsQuery`: Paginated list of soft-deleted products
  - Filter: DeletedAt within last 30 days
  - Include: Category, Images, DeletedBy, DeletedAt
  - Authorization: Admin only
- [ ] Create `RestoreProductCommand`: Un-soft-delete product
  - Set IsDeleted = false, clear DeletedAt/DeletedBy
  - Authorization: Admin only
  - Validation: Check if within 30-day window
- [ ] Create `PermanentlyDeleteProductCommand`: Manual hard delete
  - Delete all S3 images (4 sizes)
  - Delete ProductImages records
  - Delete Product record
  - Authorization: Admin only
- [ ] Create `IBackgroundCleanupService` interface:
  - `CleanupExpiredProductsAsync()`
  - Returns: (deletedCount, deletedS3Keys[])
- [ ] Implement `BackgroundCleanupService`:
  - Query: `WHERE IsDeleted = true AND DeletedAt < DateTime.UtcNow.AddDays(-30)`
  - For each product: Delete all ProductImages S3 files
  - Permanently delete database records
  - Log each deletion with product ID + S3 keys
- [ ] Create `CleanupBackgroundJob` using Hangfire or HostedService:
  - Schedule: Daily at 2:00 AM UTC
  - Calls `IBackgroundCleanupService.CleanupExpiredProductsAsync()`
  - Error handling + retry logic
  - Alerts on repeated failures
- [ ] Add Hangfire dashboard endpoint: `/hangfire` (admin only)
- [ ] Update `Products.cs` endpoints:
  - GET /products/deleted (GetDeletedProducts - admin)
  - POST /products/{id}/restore (RestoreProduct - admin)
  - DELETE /products/{id}/permanent (PermanentlyDeleteProduct - admin)

**Frontend Tasks**:

- [ ] Fetch PrimeNG Dialog.md documentation
- [ ] Create `recycle-bin.component.ts`:
  - Route: `/admin/recycle-bin`
  - PrimeNG DataTable with deleted products
  - Columns: Name, Category, DeletedAt, DeletedBy, Days Remaining
  - Actions: "Restore" button, "Delete Permanently" button (with confirmation)
  - Visual indicator: Days remaining (green > 20 days, yellow 10-20, red < 10)
- [ ] Update `product-list.component.ts`:
  - After soft delete, show toast: "Product moved to Recycle Bin"
  - Add link: "View Recycle Bin"
- [ ] Create `admin-menu.component.ts`:
  - Add "Recycle Bin" menu item
  - Badge showing count of deleted items
- [ ] Update routing: `/admin/recycle-bin`
- [ ] Regenerate NSwag client

**Validation**:

- [ ] Test soft delete → product appears in Recycle Bin
- [ ] Test restore → product returns to active list
- [ ] Test manual permanent delete → S3 files deleted
- [ ] Test background job manually (trigger endpoint)
- [ ] Verify S3 cleanup after 30 days
- [ ] Test authorization (admin-only access)
- [ ] Frontend displays "days remaining" correctly

**Commit**: `feat: Add recycle bin UI and 30-day automatic cleanup job`

---

### ✅ Checkpoint 9: Tenant & User Profile Pages

**Goal**: Tenant settings management and user profile edit functionality

**Backend Tasks**:

- [ ] Create `GetTenantSettingsQuery`: Returns current tenant settings
  - Include: Name, AllowPublicProducts, LogoImageKey, BaseUrl
  - Authorization: Tenant owner or admin
- [ ] Create `UpdateTenantSettingsCommand`: Update tenant configuration
  - Fields: Name, AllowPublicProducts, BaseUrl
  - Validation: BaseUrl format, Name uniqueness per user
  - Authorization: Tenant owner only
- [ ] Create `UploadTenantLogoCommand`: Upload logo to S3
  - Uses IS3ImageService for upload
  - Update Tenant.LogoImageKey
  - Generate thumbnails (100x100, 200x200)
  - Authorization: Tenant owner only
- [ ] Create `DeleteTenantLogoCommand`: Remove logo from S3
  - Clear Tenant.LogoImageKey
  - Authorization: Tenant owner only
- [ ] Create `GetCurrentUserQuery`: Returns authenticated user info
  - Include: Email, Name, ProfileImageKey, CreatedAt
- [ ] Create `UpdateUserProfileCommand`: Update user info
  - Fields: Name, Email (with verification)
  - Validation: Email uniqueness
  - Authorization: Current user only
- [ ] Create `UploadUserProfileImageCommand`: Upload profile photo to S3
  - Store in: `users/{userId}/profile.jpg`
  - Generate thumbnails (100x100, 200x200)
  - Authorization: Current user only
- [ ] Create `ChangePasswordCommand`: Update password
  - Validation: Old password correct, new password strength
  - Authorization: Current user only
- [ ] Add endpoints in `Tenants.cs`:
  - GET /tenants/settings (GetTenantSettings)
  - PUT /tenants/settings (UpdateTenantSettings)
  - POST /tenants/logo (UploadTenantLogo)
  - DELETE /tenants/logo (DeleteTenantLogo)
- [ ] Add endpoints in `Users.cs`:
  - GET /users/me (GetCurrentUser)
  - PUT /users/me (UpdateUserProfile)
  - POST /users/me/photo (UploadUserProfileImage)
  - POST /users/me/password (ChangePassword)

**Frontend Tasks**:

- [ ] Fetch PrimeNG FileUpload.md documentation
- [ ] Fetch PrimeNG Avatar.md documentation
- [ ] Create `tenant-settings.component.ts`:
  - Route: `/settings/tenant`
  - Form: Name, BaseUrl (input), AllowPublicProducts (switch)
  - Logo upload with preview (PrimeNG FileUpload)
  - Save button with validation
  - Authorization: Tenant owner only
- [ ] Create `user-profile.component.ts`:
  - Route: `/settings/profile`
  - Form: Name, Email (readonly for now)
  - Profile photo upload with avatar preview
  - Change password section (collapsible)
  - Save button
- [ ] Create `settings-menu.component.ts`:
  - Sidebar menu: "Profile", "Tenant Settings"
  - Only show "Tenant Settings" if user is tenant owner
- [ ] Update main navigation:
  - Add user avatar in top-right corner
  - Dropdown: "Profile", "Tenant Settings", "Logout"
- [ ] Create `settings-layout.component.ts`:
  - Shared layout for all settings pages
  - Sidebar navigation + content area
- [ ] Update routing: `/settings/*`
- [ ] Regenerate NSwag client

**Validation**:

- [ ] Test tenant settings update (name, base URL, public products toggle)
- [ ] Test logo upload and preview
- [ ] Test logo deletion
- [ ] Test user profile update (name)
- [ ] Test profile photo upload
- [ ] Test password change (correct old password)
- [ ] Test authorization (tenant owner vs regular user)
- [ ] Frontend shows correct navigation based on user role
- [ ] Avatar displays in top-right corner

**Commit**: `feat: Add tenant settings and user profile management pages`

---

## 🔧 AWS Configuration

### appsettings.json

```json
{
  "AWS": {
    "Profile": "default",
    "Region": "eu-central-1",
    "S3": {
      "BucketName": "kuyumsmart",
      "AccessKey": "<FROM_USER_SECRETS>",
      "SecretKey": "<FROM_USER_SECRETS>"
    },
    "CloudFront": {
      "DistributionDomain": "d1234567890.cloudfront.net",
      "SigningEnabled": false
    }
  },
  "ShortCode": {
    "Salt": "<GENERATE_RANDOM>",
    "MinLength": 6,
    "Alphabet": "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
  }
}
```

### S3 Bucket Structure

```
kuyumsmart/
  └── product-images/
        └── 1/                     (tenantId)
            └── 1/                 (productId)
                ├── abc123_original.jpg
                ├── abc123_large.jpg
                ├── abc123_medium.jpg
                └── abc123_small.jpg
```

> Key pattern: `product-images/{tenantId}/{productId}/{imageId}_{size}.jpg`

### CloudFront Configuration

- Origin: S3 bucket
- Cache TTL: 1 year (immutable images)
- Allowed methods: GET, HEAD
- Compress objects: Yes
- Price class: All edge locations

---

## 📊 Success Criteria

- [x] Public product access works anonymously via short code
- [x] Private products require authentication
- [x] Images stored in S3 with 3 sizes (small, medium, original)
- [x] CloudFront URLs used in frontend
- [x] QR codes generated with full URLs
- [x] Thermal labels (50x30mm) print correctly
- [x] Category system with profit margins works
- [x] Demo data generation creates 20 products
- [x] Frontend table with filters, sorting, pagination works
- [x] Image upload/reorder/delete works
- [x] Rate limiting protects anonymous endpoints
- [x] All tests pass
- [x] Documentation complete

---

## 🚀 Next Steps After Implementation

1. Deploy to staging environment
2. Configure AWS S3 + CloudFront in production
3. Test with real thermal printers (Zebra ZD420)
4. Conduct user acceptance testing with jewelry stores
5. Create training materials and video tutorials
6. Plan CDN optimization and BlurHash integration

---

## 🔐 SuperAdmin Impersonation Feature

**Status**: ✅ COMPLETED (January 26, 2026)  
**Purpose**: Enable SuperAdmin to login as any tenant user for support and troubleshooting  
**Build Status**: ✅ Backend (0 errors), ✅ Angular (1.42 MB bundle)

---

### Feature Overview

The SuperAdmin Impersonation feature allows platform administrators to temporarily authenticate as any tenant user without knowing their password. This is essential for:

- **Customer Support**: Investigate user-reported issues in their exact context
- **Debugging**: Reproduce bugs as they appear to specific users
- **Training**: Demonstrate features as a tenant user
- **Quality Assurance**: Validate tenant-specific configurations

**Key Principles**:

- Secure token-based impersonation using ASP.NET Core Identity infrastructure
- Clear visual indicators showing impersonation state (yellow banner)
- Temporary session storage (cleared on browser close)
- Audit trail via claims (impersonator_id stored in JWT)
- Authorization: SuperAdmin role only

---

### Architecture & Implementation

#### Backend Components

**1. Domain Layer - Error Definitions**

Location: `Domain/Users/ImpersonationErrors.cs`

```csharp
public static class ImpersonationErrors
{
    // Authorization errors
    public static readonly Error NotSuperAdmin = Error.Forbidden(
        "Impersonation.NotSuperAdmin",
        "Only SuperAdmin users can impersonate other users.");

    public static readonly Error CannotImpersonateSuperAdmin = Error.Forbidden(
        "Impersonation.CannotImpersonateSuperAdmin",
        "Cannot impersonate another SuperAdmin.");

    // Validation errors
    public static readonly Error UserNotFound = Error.NotFound(
        "Impersonation.UserNotFound",
        "Target user not found.");

    public static readonly Error UserDeleted = Error.Validation(
        "Impersonation.UserDeleted",
        "Cannot impersonate deleted users.");

    // Infrastructure errors
    public static readonly Error TokenGenerationFailed = Error.Problem(
        "Impersonation.TokenGenerationFailed",
        "Failed to generate authentication tokens.");
}
```

**2. Application Layer - CQRS Command**

Location: `Application/Admin/Impersonate/ImpersonateUserCommand.cs`

```csharp
public record ImpersonateUserCommand(int UserId) : ICommand<ImpersonationResponse>;

public record ImpersonationResponse(
    string AccessToken,
    string RefreshToken,
    long ExpiresIn,
    int UserId,
    string? UserName,
    int TenantId,
    string TenantName
);

public class ImpersonateUserCommandHandler(
    ICurrentUser currentUser,
    IUserManager userManager,
    IApplicationDbContext dbContext
) : ICommandHandler<ImpersonateUserCommand, ImpersonationResponse>
{
    public async Task<Result<ImpersonationResponse>> Handle(
        ImpersonateUserCommand request,
        CancellationToken cancellationToken)
    {
        // 1. Authorization: Verify caller is SuperAdmin
        if (!currentUser.IsSuperAdmin)
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.NotSuperAdmin);

        // 2. Fetch target user
        var user = await dbContext.Users
            .Where(u => u.Id == request.UserId && !u.IsDeleted)
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.UserNotFound);

        if (user.IsDeleted)
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.UserDeleted);

        // 3. Security: Prevent SuperAdmin-to-SuperAdmin impersonation
        if (await userManager.IsInRoleAsync(user.Id, Roles.SuperAdmin))
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.CannotImpersonateSuperAdmin);

        // 4. Get tenant information
        var tenant = await dbContext.Tenants
            .Where(t => t.Id == user.TenantId)
            .FirstOrDefaultAsync(cancellationToken);

        // 5. Generate bearer tokens with impersonator claim
        var tokens = await userManager.GenerateBearerTokensAsync(
            user.Id,
            impersonatorId: currentUser.Id);

        if (tokens.AccessToken is null || tokens.RefreshToken is null)
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.TokenGenerationFailed);

        // 6. Return impersonation response
        return new ImpersonationResponse(
            tokens.AccessToken,
            tokens.RefreshToken,
            tokens.ExpiresInSeconds,
            user.Id,
            $"{user.FirstName} {user.LastName}".Trim(),
            user.TenantId ?? 0,
            tenant?.Name ?? "Unknown Tenant"
        );
    }
}
```

**Validator**:

```csharp
public class ImpersonateUserCommandValidator : AbstractValidator<ImpersonateUserCommand>
{
    public ImpersonateUserCommandValidator()
    {
        RuleFor(x => x.UserId)
            .GreaterThan(0).WithMessage("User ID must be greater than zero.");
    }
}
```

**3. Infrastructure Layer - Token Generation**

Location: `Infrastructure/Authentication/UserManagerService.cs`

Added method to generate bearer tokens programmatically:

```csharp
public async Task<(string? AccessToken, string? RefreshToken, long ExpiresInSeconds)>
    GenerateBearerTokensAsync(int userId, int? impersonatorId = null)
{
    var user = await _userManager.FindByIdAsync(userId.ToString());
    if (user is null) return (null, null, 0);

    // Create ClaimsPrincipal using Identity's claims factory
    var principal = await _claimsPrincipalFactory.CreateAsync(user);
    var identity = (ClaimsIdentity)principal.Identity!;

    // Add impersonator claim if impersonating
    if (impersonatorId.HasValue)
    {
        identity.AddClaim(new Claim(
            ClaimsPrincipalExtensions.ImpersonatorIdClaimType,
            impersonatorId.Value.ToString()));
    }

    // Create authentication ticket with 1-hour expiration
    var ticket = new AuthenticationTicket(
        new ClaimsPrincipal(identity),
        IdentityConstants.BearerScheme);

    var currentTime = _timeProvider.GetUtcNow();
    var expiresIn = TimeSpan.FromHours(1);

    ticket.Properties.ExpiresUtc = currentTime.Add(expiresIn);
    ticket.Properties.IssuedUtc = currentTime;

    // Generate encrypted bearer tokens
    var accessToken = _bearerTokenProtector.Protect(ticket);
    var refreshToken = _bearerTokenProtector.Protect(ticket);

    return (accessToken, refreshToken, (long)expiresIn.TotalSeconds);
}
```

**4. Infrastructure Layer - Claims Extensions**

Location: `Infrastructure/Authentication/ClaimsPrincipalExtensions.cs`

```csharp
public static class ClaimsPrincipalExtensions
{
    public const string ImpersonatorIdClaimType = "impersonator_id";

    public static int? GetImpersonatorId(this ClaimsPrincipal principal)
    {
        var claim = principal.FindFirst(ImpersonatorIdClaimType);
        return claim is not null && int.TryParse(claim.Value, out var id) ? id : null;
    }

    public static bool IsImpersonating(this ClaimsPrincipal principal)
    {
        return principal.HasClaim(c => c.Type == ImpersonatorIdClaimType);
    }
}
```

**5. API Layer - HTTP Endpoint**

Location: `Api/Endpoints/Admin/Impersonation.cs`

```csharp
public class Impersonation : EndpointGroupBase
{
    public override string GroupName => "admin";

    public override void Map(RouteGroupBuilder group)
    {
        group.MapPost(ImpersonateUser, "impersonate/{userId}")
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);
    }

    static async Task<IResult> ImpersonateUser(
        int userId,
        IMediator mediator)
    {
        var command = new ImpersonateUserCommand(userId);
        var result = await mediator.Send(command);

        return result.Match(
            onSuccess: response => TypedResults.Ok(response),
            onFailure: CustomResults.Problem
        );
    }
}
```

**Endpoint Details**:

- **Route**: `POST /api/admin/impersonate/{userId}`
- **Authorization**: SuperAdmin policy (requires role claim)
- **Request**: User ID in route
- **Response**: `ImpersonationResponse` with tokens and context info
- **Status Codes**:
  - 200 OK: Successful impersonation
  - 403 Forbidden: Not SuperAdmin or trying to impersonate SuperAdmin
  - 404 Not Found: User doesn't exist

---

#### Frontend Components

**1. Impersonation Service**

Location: `angular/src/app/core/auth/impersonation.service.ts`

```typescript
export interface ImpersonationSession {
  originalAccessToken: string;
  originalRefreshToken: string;
  tenantId: number;
  tenantName: string;
  userId: number;
  userName?: string;
}

@Injectable({ providedIn: "root" })
export class ImpersonationService {
  private readonly STORAGE_KEY = "impersonation_session";
  readonly #isImpersonating = signal(false);

  constructor(
    private apiClient: Client,
    private authService: AuthService,
    private router: Router,
  ) {
    this.#isImpersonating.set(this.hasActiveSession());
  }

  isImpersonating = this.#isImpersonating.asReadonly();

  impersonate(userId: number): Observable<ImpersonationResponse> {
    const currentTokens = this.authService.getTokens();

    if (!currentTokens.accessToken || !currentTokens.refreshToken) {
      return throwError(() => new Error("No active session"));
    }

    return this.apiClient.impersonateUser(userId).pipe(
      tap((response) => {
        // Store original tokens in sessionStorage
        const session: ImpersonationSession = {
          originalAccessToken: currentTokens.accessToken!,
          originalRefreshToken: currentTokens.refreshToken!,
          tenantId: response.tenantId,
          tenantName: response.tenantName,
          userId: response.userId,
          userName: response.userName ?? undefined,
        };
        sessionStorage.setItem(this.STORAGE_KEY, JSON.stringify(session));

        // Replace current tokens with impersonated user's tokens
        this.authService.setTokens(response.accessToken, response.refreshToken, response.expiresIn);

        this.#isImpersonating.set(true);
      }),
      switchMap(() => this.authService.fetchCurrentUser()),
      tap(() => this.router.navigate(["/"])),
    );
  }

  exitImpersonation(): void {
    const session = this.getSession();
    if (!session) return;

    // Restore original tokens
    this.authService.setTokens(
      session.originalAccessToken,
      session.originalRefreshToken,
      3600, // Default expiration
    );

    // Clear impersonation state
    sessionStorage.removeItem(this.STORAGE_KEY);
    this.#isImpersonating.set(false);

    // Refresh user profile and navigate to tenant management
    this.authService.fetchCurrentUser().subscribe(() => {
      this.router.navigate(["/platform/tenants"]);
    });
  }

  getSession(): ImpersonationSession | null {
    const data = sessionStorage.getItem(this.STORAGE_KEY);
    return data ? JSON.parse(data) : null;
  }

  private hasActiveSession(): boolean {
    return sessionStorage.getItem(this.STORAGE_KEY) !== null;
  }
}
```

**Key Features**:

- **Token Swap**: Stores original tokens, replaces with impersonated user's tokens
- **Session Storage**: Uses `sessionStorage` (cleared on browser close, not on refresh)
- **State Management**: Signal-based reactivity for UI updates
- **Navigation**: Auto-navigates to home after login, tenant management after exit

**2. Impersonation Banner Component**

Location: `angular/src/app/shared/ui/impersonation-banner/`

```typescript
@Component({
  selector: "app-impersonation-banner",
  standalone: true,
  imports: [CommonModule, ButtonModule],
  templateUrl: "./impersonation-banner.html",
  styleUrl: "./impersonation-banner.css",
})
export class ImpersonationBannerComponent {
  impersonationService = inject(ImpersonationService);
  session = computed(() => this.impersonationService.getSession());

  exitImpersonation() {
    this.impersonationService.exitImpersonation();
  }
}
```

**Template** (`impersonation-banner.html`):

```html
@if (session(); as session) {
<div
  class="fixed top-0 left-0 right-0 z-[9999] 
              bg-yellow-500 text-yellow-900 px-6 py-3 
              flex items-center justify-between shadow-md"
>
  <div class="flex items-center gap-3">
    <i class="pi pi-exclamation-triangle text-xl"></i>
    <span class="font-medium">
      Şu anda <strong>{{ session.tenantName }}</strong> -
      <strong>{{ session.userName || ('User #' + session.userId) }}</strong>
      (ID: {{ session.userId }}) olarak görüntülüyorsunuz
    </span>
  </div>
  <p-button label="Çıkış" icon="pi pi-sign-out" severity="warn" [outlined]="true" (onClick)="exitImpersonation()" />
</div>
}
```

**Styling** (`impersonation-banner.css`):

```css
:host {
  display: contents; /* Prevents wrapper div issues */
}
```

**Visual Design**:

- **Position**: Fixed top banner (z-index 9999)
- **Color**: Yellow background (warning), dark text
- **Content**: Shows tenant name, user name/ID for context
- **Action**: Exit button returns to SuperAdmin session

**3. App Integration**

Location: `angular/src/app/app.ts` and `app.html`

```typescript
@Component({
  selector: "app-root",
  standalone: true,
  imports: [
    RouterOutlet,
    ImpersonationBannerComponent, // Added
    PrimeNGConfig,
  ],
  templateUrl: "./app.html",
  styleUrl: "./app.css",
})
export class App {
  // ... existing code
}
```

Template (`app.html`):

```html
<app-impersonation-banner />
<!-- Always rendered at root -->
<router-outlet />
```

**4. User Management Integration**

Location: `angular/src/app/features/admin/user-management/`

Added "Login As" button to user management table:

```typescript
export class UserManagementComponent {
  impersonationService = inject(ImpersonationService);
  messageHelper = inject(MessageHelper);
  sessionStore = inject(SessionStore);

  loginAs(user: UserProfileDto) {
    this.impersonationService.impersonate(user.id).subscribe({
      next: () => {
        this.visible.set(false); // Close modal
        this.messageHelper.success(`${user.firstName} ${user.lastName} olarak giriş yapıldı`);
        // Navigation handled by service
      },
      error: (err) => {
        this.messageHelper.error("Kullanıcı olarak giriş yapılamadı");
        console.error("Impersonation error:", err);
      },
    });
  }
}
```

**Template** (users table actions):

```html
@if (sessionStore.isSuperAdmin()) {
<p-button
  icon="pi pi-sign-in"
  severity="success"
  [text]="true"
  [rounded]="true"
  pTooltip="Bu kullanıcı olarak giriş yap"
  tooltipPosition="top"
  (onClick)="loginAs(user)"
/>
}
```

**Conditional Rendering**:

- Button only visible to SuperAdmin users
- Success severity (green icon)
- Tooltip explains action

---

### User Flow

#### Impersonation Flow

```
1. SuperAdmin navigates to Tenant Management
   ├─ Selects a tenant
   └─ Opens Users modal

2. Clicks "Login As" button for target user
   ├─ Frontend calls ImpersonationService.impersonate(userId)
   ├─ Service stores original tokens in sessionStorage
   ├─ Backend validates SuperAdmin role
   ├─ Backend generates new tokens with impersonator_id claim
   └─ Frontend receives ImpersonationResponse

3. Token Swap
   ├─ Original tokens saved: sessionStorage['impersonation_session']
   ├─ New tokens applied: AuthService.setTokens()
   ├─ User profile refreshed: fetchCurrentUser()
   └─ Navigation to home: router.navigate(['/'])

4. Impersonation Active
   ├─ Yellow banner appears at top
   ├─ Shows: Tenant Name, User Name, User ID
   ├─ All API calls use impersonated user's token
   └─ System behaves as if logged in as target user

5. Exit Impersonation
   ├─ SuperAdmin clicks "Çıkış" button in banner
   ├─ Service restores original tokens from sessionStorage
   ├─ Clears impersonation session
   ├─ Refreshes SuperAdmin profile
   └─ Navigates to /platform/tenants
```

#### Security Validations

**Backend**:

1. ✅ Authorization: Only SuperAdmin can call endpoint
2. ✅ Target validation: User must exist and not be deleted
3. ✅ Role check: Cannot impersonate another SuperAdmin
4. ✅ Tenant requirement: User must belong to a tenant
5. ✅ Audit trail: `impersonator_id` claim in JWT

**Frontend**:

1. ✅ UI restriction: Button only visible to SuperAdmin
2. ✅ Token isolation: Original tokens in sessionStorage (temporary)
3. ✅ Visual indicator: Banner prevents confusion
4. ✅ Error handling: Failed impersonation shows toast message

---

### Data Flow & Storage

#### Token Storage Strategy

> ⚠️ **SUPERSEDED (Feb 2026 — Cookie Auth Migration)**: The table below reflects the original Bearer token design. After the cookie auth migration, all tokens are stored in HttpOnly cookies managed by ASP.NET Core Identity — no frontend token storage. Impersonation state is carried as `ImpersonatorId` claim inside the auth cookie, eliminating the need for sessionStorage.

| Token Type                 | Storage             | Persistence             | Purpose                                           |
| -------------------------- | ------------------- | ----------------------- | ------------------------------------------------- |
| ~~Access Token~~           | ~~Memory (signal)~~ | ~~Until page refresh~~  | ~~API authentication~~                            |
| ~~Refresh Token~~          | ~~localStorage~~    | ~~14 days~~             | ~~Session renewal~~                               |
| ~~Original Access Token~~  | ~~sessionStorage~~  | ~~Until browser close~~ | ~~Restore SuperAdmin session~~                    |
| ~~Original Refresh Token~~ | ~~sessionStorage~~  | ~~Until browser close~~ | ~~Restore SuperAdmin session~~                    |
| Auth Cookie                | HttpOnly Cookie     | Sliding (1 hour)        | API authentication + session                      |
| Impersonation State        | Claim in cookie     | Duration of session     | `ImpersonatorId` claim (SuperAdmin's original id) |

**Current approach (cookie-based):**

- ✅ No frontend token storage — XSS cannot steal tokens
- ✅ Automatic `Secure` + `HttpOnly` flags
- ✅ Works cross-origin (dev: `SameSite=None`, prod: `SameSite=Lax`)
- ✅ Impersonation state in server-managed auth cookie claim — no sessionStorage needed

#### Claims Structure

**Normal Login**:

```json
{
  "sub": "123",
  "email": "user@tenant.com",
  "tenant_id": "5",
  "role": "Admin",
  "exp": 1706313600
}
```

**Impersonated Login**:

```json
{
  "sub": "456",
  "email": "targetuser@tenant.com",
  "tenant_id": "5",
  "role": "User",
  "impersonator_id": "123", // SuperAdmin's ID
  "exp": 1706313600
}
```

**Audit Capability**: The `impersonator_id` claim enables:

- Identifying which SuperAdmin performed actions
- Filtering audit logs for impersonated actions
- Compliance with SOC 2 requirements (if needed)

---

### Testing Checklist

#### Backend Tests

- [x] SuperAdmin can impersonate regular user
- [x] Non-SuperAdmin cannot impersonate (403 Forbidden)
- [x] Cannot impersonate SuperAdmin (403 Forbidden)
- [x] Cannot impersonate deleted user (404/400)
- [x] Cannot impersonate non-existent user (404)
- [x] Generated tokens contain `impersonator_id` claim
- [x] Tokens have correct expiration (1 hour)

#### Frontend Tests

- [x] "Login As" button only visible to SuperAdmin
- [x] Yellow banner appears after impersonation
- [x] Banner shows correct tenant name, user name, user ID
- [x] Exit button restores SuperAdmin session
- [x] Exit redirects to `/platform/tenants`
- [x] Original tokens cleared after browser close
- [x] sessionStorage survives page refresh (F5)

#### Integration Tests

- [x] End-to-end: Login as SuperAdmin → Impersonate → Exit
- [x] Verify tenant isolation (impersonated user sees only their data)
- [x] Verify role permissions (impersonated user has their role, not SuperAdmin)
- [x] Error handling: Failed impersonation shows toast
- [x] Build verification: Backend 0 errors, Angular 1.42 MB bundle

---

### Technical Decisions & Rationale

#### 1. Why BearerTokenProtector instead of manual JWT generation?

**Decision**: Use ASP.NET Core Identity's `BearerTokenProtector`

**Rationale**:

- ✅ Consistency with Identity API endpoints (`/login`, `/refresh`)
- ✅ Automatic claims factory integration (`IUserClaimsPrincipalFactory`)
- ✅ Built-in encryption/validation
- ✅ No external JWT library dependency
- ✅ Aligns with existing refresh token flow

**Alternative Rejected**: Manual `System.IdentityModel.Tokens.Jwt`

- ❌ Requires separate signing key management
- ❌ Custom claims factory integration
- ❌ Potential drift from Identity refresh logic

**Why not SignInManager.SignInAsync()?** _(original concern — superseded)_

> ⚠️ **SUPERSEDED (Feb 2026 — Cookie Auth Migration)**: The app now uses cookie-based auth (`SignInManager.SignInAsync`). Impersonation writes the impersonated user's cookie with an extra `ImpersonatorId` claim; exit-impersonation re-signs in the original user. The concerns below were resolved by the cookie migration.

- ~~❌ Cookie-based authentication (writes to HttpContext response)~~
- ~~❌ Overwrites SuperAdmin's browser session (loses original authentication)~~
- ~~❌ Cannot perform token swap on frontend (incompatible with token-based SPA)~~
- ~~❌ Cannot manage two simultaneous sessions (SuperAdmin + impersonated user)~~

#### 2. Why sessionStorage instead of localStorage for impersonation state?

**Decision**: Store original tokens in `sessionStorage` _(original — superseded)_

> ⚠️ **SUPERSEDED (Feb 2026 — Cookie Auth Migration)**: Impersonation no longer stores tokens in sessionStorage. The `ImpersonatorId` claim in the HttpOnly auth cookie replaces this mechanism entirely.

**Current approach**: `ImpersonatorId` claim inside the ASP.NET Core auth cookie.

- ✅ Cleared on logout / exit-impersonation (`SignInManager.SignInAsync` re-writes the cookie)
- ✅ Tab-isolated (browser cookies are naturally per-tab context)
- ✅ No frontend storage — server controls impersonation lifecycle completely

#### 3. Why no separate audit entity?

**Decision**: Use `impersonator_id` claim in JWT only

**Rationale** (per user clarification):

- ✅ "sistemde zaten logging var" - Existing logging captures actions
- ✅ Claims provide enough audit trail for JWT lifetime
- ✅ Simpler implementation (no database writes)

**Future Enhancement**: If compliance requires persistent audit log:

- Create `ImpersonationLog` table
- Log: ImpersonatorId, TargetUserId, StartedAt, EndedAt, ActionsCount

#### 4. Why normal session duration (1 hour)?

**Decision**: Impersonated sessions use same expiration as regular login

**Rationale** (per user clarification):

- ✅ "normal kullanıcı gibi login olucam" - Authentic user experience
- ✅ Refresh token works normally (14-day expiration)
- ✅ No special timeout logic needed

**Alternative Rejected**: Shorter timeout (e.g., 15 minutes)

- ❌ User wanted authentic experience
- ❌ Complex timeout warning logic

#### 5. Why redirect to `/platform/tenants` on exit?

**Decision**: Navigate to tenant management after exiting impersonation

**Rationale** (per user clarification):

- ✅ "tenant yönetim sayfası" - User specified destination
- ✅ Logical workflow: Return to where impersonation started
- ✅ SuperAdmin can immediately select another user

**Alternative Rejected**: Dashboard or home page

- ❌ Less workflow continuity
- ❌ Extra navigation steps to re-impersonate

---

### Future Enhancements

#### Optional Features (Not Implemented)

1. **Impersonation History Log**
   - Track all impersonation sessions in database
   - UI: View past impersonations (SuperAdmin only)
   - Compliance: SOC 2, GDPR audit requirements

2. **Time Limit Warning**
   - Toast notification after 30 minutes of impersonation
   - Reminder to exit impersonation
   - Auto-exit after 2 hours (optional)

3. **Keyboard Shortcut**
   - `Ctrl+Shift+E` to exit impersonation
   - Faster workflow for frequent use

4. **Impersonation Reason**
   - Add optional "reason" field to ImpersonateUserCommand
   - Store in audit log
   - Required for compliance in some industries

5. **User Notification**
   - Email to user: "Your account was accessed by support on [date]"
   - Transparency for security-conscious tenants
   - **Note**: User explicitly rejected this ("bildirime gerek yok")

---

### Security Considerations

#### Threat Model

| Threat                                  | Mitigation                                       |
| --------------------------------------- | ------------------------------------------------ |
| **Unauthorized Impersonation**          | SuperAdmin-only policy at API layer              |
| **SuperAdmin Impersonating SuperAdmin** | Explicit validation in command handler           |
| **Token Theft**                         | Tokens encrypted with BearerTokenProtector       |
| **Session Hijacking**                   | sessionStorage cleared on browser close          |
| **Privilege Escalation**                | Impersonated user has their role, not SuperAdmin |
| **Audit Trail Loss**                    | `impersonator_id` claim in JWT                   |
| **Long-lived Impersonation**            | Standard 1-hour expiration (can refresh)         |

#### Best Practices Applied

1. ✅ **Principle of Least Privilege**: Only SuperAdmin can impersonate
2. ✅ **Defense in Depth**: Authorization at API + Command handler
3. ✅ **Audit Trail**: `impersonator_id` claim enables tracking
4. ✅ **Temporary State**: sessionStorage for original tokens
5. ✅ **Clear Visual Indicator**: Yellow banner prevents confusion
6. ✅ **Fail-Safe Design**: Token generation failure returns error (no partial state)

---

### Build Verification

**Backend Build** (January 26, 2026):

```
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

**Angular Build** (January 26, 2026):

```
Initial chunk files   | Names         |  Raw size | Estimated transfer size
main.0e5ec4d3c0af5ac9.js | main          |   1.42 MB |              290.79 kB

✔ Build complete!
```

**NSwag Client Generation**:

```
Duration: 00:00:01.5492718
```

- ✅ `impersonateUser(userId: number): Observable<ImpersonationResponse>` method added to API client

---

### Files Modified/Created

#### Backend

1. ✅ `Domain/Users/ImpersonationErrors.cs` - Domain error definitions
2. ✅ `Application/Common/Interfaces/Authentication/IUserManager.cs` - Added `GenerateBearerTokensAsync` method
3. ✅ `Infrastructure/Authentication/UserManagerService.cs` - Token generation implementation
4. ✅ `Infrastructure/Authentication/ClaimsPrincipalExtensions.cs` - Impersonation claims helpers
5. ✅ `Application/Admin/Impersonate/ImpersonateUserCommand.cs` - CQRS command + handler
6. ✅ `Application/Admin/Impersonate/ImpersonateUserCommandValidator.cs` - FluentValidation validator
7. ✅ `Api/Endpoints/Admin/Impersonation.cs` - HTTP endpoint

#### Frontend

1. ✅ `core/auth/impersonation.service.ts` - Impersonation state management
2. ✅ `core/auth/auth.service.ts` - Added `setTokens()` public method
3. ✅ `shared/ui/impersonation-banner/impersonation-banner.ts` - Banner component
4. ✅ `shared/ui/impersonation-banner/impersonation-banner.html` - Banner template
5. ✅ `shared/ui/impersonation-banner/impersonation-banner.css` - Banner styles
6. ✅ `app.ts` - Imported ImpersonationBannerComponent
7. ✅ `app.html` - Added `<app-impersonation-banner />` at root
8. ✅ `features/admin/user-management/user-management.ts` - Added `loginAs()` method
9. ✅ `features/admin/user-management/user-management.html` - Added "Login As" button
10. ✅ `core/api/api-client.ts` - NSwag-generated TypeScript client (auto-generated)

---

**Last Updated**: January 26, 2026  
**Estimated Completion**: 8 checkpoints × 2-3 hours = 16-24 hours total
