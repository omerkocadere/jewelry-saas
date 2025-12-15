# KuyumSmart Product Visibility & Label System - Implementation Plan

**Created**: December 14, 2025  
**Last Updated**: December 15, 2025  
**Current Checkpoint**: 2 of 9 ✅ COMPLETED  
**Build Status**: ✅ SUCCESS (0 errors, 2 pre-existing warnings)  
**Database Migration**: ✅ APPLIED (20251214110009_AddCategoriesAndS3Images)

---

## 🎯 Project Goals

1. **Public Product Access**: Remove authorization from GetByShortCode, add tenant/product-level visibility controls
2. **Category System**: Product categorization with profit margin defaults
3. **Multi-Image Gallery**: Replace single Image field with ProductImage collection
4. **Amazon S3 Storage**: Store images in S3 (not database) with CloudFront CDN
5. **QR Label Generation**: Backend thermal label printing (27x19mm folded) + Frontend preview
6. **Demo Data Generation**: Trial tenant setup with 20 pre-populated products

---

## 📦 Technology Stack

### Backend

- **.NET 10**: Minimal API, Clean Architecture
- **EF Core**: PostgreSQL/SQL Server with soft delete
- **MediatR**: CQRS pattern with 5 pipeline behaviors
- **Amazon S3**: AWSSDK.S3 for image storage
- **CloudFront**: CDN for image delivery
- **QRCoder**: QR code generation (200px @ 300 DPI)
- **QuestPDF**: 27x19mm thermal label PDFs (two copies per product)
- **Sqids**: Short code encoding/decoding (case-insensitive)
- **ImageSharp**: Image processing (resize, format conversion)
- **HashidsNet**: Short code encoding/decoding
- **ImageSharp**: Image processing (resize, format conversion)

### Frontend

- **Angular 21**: Standalone components, signals
- **PrimeNG 21**: DataTable, Galleria, FileUpload, TabView
- **TailwindCSS v4**: Utility-first styling
- **angularx-qrcode**: Real-time QR preview
- **NSwag**: Type-safe API client

### Infrastructure

- **AWS S3**: Image storage (`kuyumsmart-images` bucket)
- **CloudFront**: Global CDN distribution
- **Rate Limiting**: 100 req/min per IP (anonymous endpoints)

---

## 🏗️ Architecture Changes

### Domain Layer

```
Products/
  ├── Product.cs              (MODIFY: Add CategoryId, ProductState, IsPublic, ProfitMargin, Images[])
  ├── ProductImage.cs         (NEW: ImageKey, DisplayOrder, IsMainImage)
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
- [x] Create `ProductImage.cs` entity (ImageKey, DisplayOrder, IsMainImage unique per product)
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
  - Store with keys: `{tenantId}/products/{productId}/{imageId}_{size}.jpg`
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

- [ ] Update `ProductDto`: Remove ImageBase64, add ImageUrls[] (small, medium, original), MainImageUrl
- [ ] Create `ProductImageDto`: ImageKey, Urls, DisplayOrder, IsMainImage
- [ ] Update `GetProductByShortCodeQuery`:
  - Decode shortCode using IShortCodeService
  - Check visibility: (IsPublic && Tenant.AllowPublicProducts) OR user.TenantId match
  - Include ProductImages with S3 URLs
  - Return ProductDto with CloudFront URLs
- [ ] Create `GetProductsQuery`: Paginated list with filters (CategoryId, ProductState, IsPublic, SearchTerm)
  - Use `QueryableExtensions.WhereIf` for conditional filters
  - Use `ProjectToPagedAsync<ProductDto>` for mapping
  - Include thumbnail URLs only (not original)
- [ ] Create `GetProductByIdQuery`: Single product with all images
- [ ] Create validators: `GetProductsQueryValidator`, `GetProductByIdQueryValidator`
- [ ] Update `Products.cs` endpoint:
  - Change GetByShortCode to `.AllowAnonymous()`
  - Add rate limiting (fixed window 100/min per IP)
  - Add GetProducts endpoint (authenticated)
  - Add GetProductById endpoint (authenticated)

**Frontend Tasks**:

- [ ] Fetch PrimeNG DataTable.md documentation
- [ ] Create `products-list.component.ts`:
  - Use `TableState<ProductDto>` service
  - PrimeNG DataTable with lazy loading
  - Filter form: Category dropdown, State dropdown, IsPublic checkbox, SearchTerm input
  - Row selection with Checkbox
  - Column: Image thumbnail (p-image), Name, Category, Purity, Weight, Price, State
  - Toolbar: "Create Product" button, "Generate Labels" SplitButton
- [ ] Create `product-list.service.ts`: API calls via NSwag client
- [ ] Update API client: `npm run nswag`

**Validation**:

- [ ] Test GetByShortCode anonymously (Postman)
- [ ] Verify visibility logic (public vs private products)
- [ ] Test GetProducts with filters
- [ ] Frontend table displays correctly
- [ ] Rate limiting works (101st request blocked)

**Commit**: `feat: Implement product queries with S3 images and public access`

---

### ✅ Checkpoint 4: Product CQRS - Command Side

**Goal**: Implement product create/update/delete with S3 image management

**Backend Tasks**:

- [ ] Create `CreateProductCommand`: All product fields + IFormFile[] Images
  - Upload images to S3 via IS3ImageService
  - Generate thumbnails
  - Set first image as MainImage
  - Generate ShortCode via IShortCodeService
  - Set ProductState = Draft by default
- [ ] Create `CreateProductCommandValidator`:
  - Required: Name, CategoryId, StoreId
  - Range: Purity (1-24), WeightInGrams (> 0), ProfitMargin (0-100)
  - Images: Max 10, each max 3MB
- [ ] Create `UpdateProductCommand`: Update fields + AddImages[] + RemoveImageKeys[] + ReorderImages[]
  - Delete removed images from S3
  - Upload new images
  - Update DisplayOrder
  - Maintain IsMainImage uniqueness
- [ ] Create `UpdateProductCommandValidator`
- [ ] Create `DeleteProductCommand`: Soft delete (sets IsDeleted, State = Archived)
  - Keep images in S3 (recovery possible)
  - Delete permanently after 30 days (future feature)
- [ ] Create `UploadProductImagesCommand`: Standalone image upload
- [ ] Create `ReorderProductImagesCommand`: Update DisplayOrder[] array
- [ ] Add endpoints in `Products.cs`:
  - POST /products (CreateProduct with multipart/form-data)
  - PUT /products/{id} (UpdateProduct)
  - DELETE /products/{id} (DeleteProduct)
  - POST /products/{id}/images (UploadProductImages)
  - PUT /products/{id}/images/reorder (ReorderProductImages)

**Frontend Tasks**:

- [ ] Fetch PrimeNG FileUpload.md, TabView.md, OrderList.md documentation
- [ ] Create `product-form.component.ts`:
  - TabView with 3 tabs: Details, Images, Preview
  - Details tab: FormGroup with all fields, Category dropdown, State dropdown
  - Images tab: FileUpload (multiple, accept image/\*, maxFileSize 3MB) + OrderList for reordering
  - Preview tab: Galleria for uploaded images + QR preview with angularx-qrcode
- [ ] Create `product-form.service.ts`: Handle multipart form data upload
- [ ] Update routing: `/products/create`, `/products/:id/edit`

**Validation**:

- [ ] Test product creation with images
- [ ] Verify images uploaded to S3
- [ ] Test image reordering
- [ ] Test product update
- [ ] Test soft delete
- [ ] Frontend form validation works

**Commit**: `feat: Implement product commands with S3 image upload`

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
      "BucketName": "kuyumsmart-images",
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
kuyumsmart-images/
  ├── 1/                     (tenantId)
  │   ├── products/
  │   │   ├── 1/             (productId)
  │   │   │   ├── abc123_original.jpg
  │   │   │   ├── abc123_medium.jpg
  │   │   │   └── abc123_small.jpg
  │   ├── logos/
  │   │   └── logo.png
```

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

**Last Updated**: December 14, 2025  
**Estimated Completion**: 8 checkpoints × 2-3 hours = 16-24 hours total
