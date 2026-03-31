# Plan: Bulk Permanent Delete from Trash

## TL;DR

Add checkbox selection to the trash table and a "Delete Selected" / "Empty Trash" action. Backend receives a list of product IDs, deletes them from DB in one transaction, then cleans up S3 images in chunked batches (max 250 image keys = 1000 S3 objects per request). Failed S3 deletions go to the existing OrphanedS3Image retry queue.

## Key Design Decision: S3 Controlled Deletion

**Problem:** 50 products × 5 images × 4 size variants = 1000 S3 objects. AWS DeleteObjects API has a hard limit of 1000 objects per request. Exceeding this causes the entire request to fail.

**Solution:** Chunk at the infrastructure level inside `DeleteProductImagesAsync`:

- Group image keys into chunks of 250 (= 1000 S3 objects per chunk)
- Execute each chunk as a separate `DeleteObjectsAsync` call
- Per-chunk error isolation: one chunk failing doesn't block others
- Aggregate all chunk results into a single `S3BatchDeleteResult`
- Failed keys from any chunk → OrphanedS3Image retry queue

**Worst case:** 100 products × 5 images = 500 keys → 2 chunks → 2 S3 API calls (~200-500ms each) → ~1 second total. Acceptable for a user-initiated bulk operation.

---

## Phase 1: Infrastructure — S3 Chunking Fix

**Why first:** This is a latent bug. Even without bulk delete, any call to `DeleteProductImagesAsync` with 251+ image keys will fail. Must fix before adding bulk endpoints.

### Step 1.1: Add chunking to `DeleteProductImagesAsync`

- **File:** `backend/Infrastructure/Services/S3/S3ImageService.cs` — `DeleteProductImagesAsync()` (line ~186)
- Chunk `imageKeys` into groups of 250 before creating `DeleteObjectsRequest`
- For each chunk: call `DeleteObjectsAsync`, collect results
- Merge all chunk results: union `SuccessfulKeys`, union `FailedKeys`
- Return single aggregated `S3BatchDeleteResult`
- No interface change needed — `IS3ImageService.DeleteProductImagesAsync(List<string>)` signature stays the same

---

## Phase 2: Backend — BulkPermanentDeleteCommand

### Step 2.1: Create command + handler

- **New file:** `backend/Application/Products/BulkPermanentDelete/BulkPermanentDeleteProductsCommand.cs`
- Command: `BulkPermanentDeleteProductsCommand(List<int> ProductIds) : ICommand<BulkDeleteResultDto>, ITenantScoped, ICacheInvalidating`
- Response DTO: `BulkDeleteResultDto { int SuccessCount, int FailedCount, List<BulkDeleteFailure> Failures }`
- `BulkDeleteFailure { int ProductId, string Code, string ErrorCode }`

**Handler logic:**

1. Load all products with `.Include(p => p.Images).Where(p => ProductIds.Contains(p.Id) && p.State == ProductState.Deleted)`
2. Validate: if any ID not found or not in trash → return error listing missing IDs (fail-fast, no partial delete)
3. Collect ALL image keys from all products: `products.SelectMany(p => p.Images.Select(i => i.ImageKey))`
4. For each product: `product.Images.Clear()`
5. `context.Products.RemoveRange(products)` — SoftDeleteInterceptor handles IsDeleted=true
6. `await context.SaveChangesAsync()` — single transaction commits
7. Call `s3Service.DeleteProductImagesAsync(allImageKeys)` — chunked internally
8. Route failures to `AddToRetryQueueAsync` (extract from existing PermanentDeleteProductCommand into shared helper or duplicate)
9. Return `BulkDeleteResultDto` with counts

### Step 2.2: Create validator

- **New file:** `backend/Application/Products/BulkPermanentDelete/BulkPermanentDeleteProductsCommandValidator.cs`
- `ProductIds` must not be empty
- `ProductIds` max count: 100 (safety limit)
- Each ID must be > 0
- No duplicate IDs

### Step 2.3: Create domain errors

- **File:** `backend/Domain/Products/ProductErrors.cs`
- Add `BulkPermanentDeleteNotAllInTrash(List<int> missingIds)` error
- Add `BulkPermanentDeleteEmpty` error

### Step 2.4: Register API endpoint

- **File:** `backend/Api/Endpoints/Products.cs`
- Add `POST /api/products/trash/bulk-delete`
- Accept `BulkPermanentDeleteProductsCommand` as body (JSON, not form)
- Named static method: `BulkPermanentDeleteProducts`
- Use POST (not DELETE) because body contains list of IDs — some proxies strip DELETE bodies

### Step 2.5 (optional): EmptyTrashCommand

- **New file:** `backend/Application/Products/EmptyTrash/EmptyTrashCommand.cs`
- Command: `EmptyTrashCommand(int? StoreId) : ICommand<BulkDeleteResultDto>, ITenantScoped`
- Queries all trashed products for the tenant (optionally filtered by StoreId)
- Same delete logic as BulkPermanentDelete but without explicit ID list
- Endpoint: `POST /api/products/trash/empty`
- **Decision needed:** Should this be a separate feature or V1?

---

## Phase 3: Frontend — Selection UI & Bulk Actions

### Step 3.1: Add selection signal and checkbox column

- **File:** `angular/src/app/features/products/product-trash/products-trash.ts`
- Add `readonly selectedProducts = signal<DeletedProductDto[]>([])` (same pattern as product-list)
- Bind to PrimeNG table `[(selection)]="selectedProducts"` with `dataKey="id"`

### Step 3.2: Add checkbox column to table

- **File:** `angular/src/app/features/products/product-trash/product-trash.html`
- Add `<p-tableHeaderCheckbox />` in header
- Add `<p-tableCheckbox [value]="product" />` in each row
- Follow exact same pattern as `product-list.html`

### Step 3.3: Add selection action bar

- **File:** `angular/src/app/features/products/product-trash/product-trash.html`
- Show `p-message` bar when `selectedProducts().length > 0` (same pattern as product-list)
- Content: "{count} items selected" + "Clear Selection" button + "Delete Selected" button (danger)
- Optionally: "Empty Trash" button visible when nothing is selected (or always in the header)

### Step 3.4: Implement bulk delete method

- **File:** `angular/src/app/features/products/product-trash/products-trash.ts`
- `bulkPermanentDelete()` method:
  1. Collect IDs from `selectedProducts()`
  2. Show serious confirmation dialog (extra warning about permanence + count)
  3. Call new API method `api.bulkPermanentDeleteProducts(ids)`
  4. On success: show toast with count, clear selection, reload table
  5. On partial failure: show warning toast with failure details

### Step 3.5: Add translations

- **Files:** `angular/public/assets/i18n/tr.json`, `en.json`, `de.json`
- Keys: `productTrash.bulkDeleteConfirm`, `productTrash.bulkDeleteHeader`, `productTrash.bulkDeleteSuccess`, `productTrash.selectionBar`, `productTrash.emptyTrash`, etc.

### Step 3.6: Regenerate NSwag client

- After backend is running: `cd angular && npm run nswag`
- Verify new `bulkPermanentDeleteProducts` method appears in `api-client.ts`

---

## Relevant Files

- `backend/Infrastructure/Services/S3/S3ImageService.cs` (line ~186) — add chunking to `DeleteProductImagesAsync`
- `backend/Application/Products/PermanentDeleteProduct/PermanentDeleteProductCommand.cs` — reference for retry queue logic
- `backend/Application/Common/Interfaces/Services/IS3ImageService.cs` — no changes needed (interface unchanged)
- `backend/Domain/Products/ProductErrors.cs` — add bulk delete errors
- `backend/Api/Endpoints/Products.cs` — add bulk delete endpoint
- `angular/src/app/features/products/product-trash/products-trash.ts` — add selection + bulk action
- `angular/src/app/features/products/product-trash/product-trash.html` — add checkboxes + action bar
- `angular/src/app/features/products/product-list/product-list.html` — **reference** for selection bar pattern
- `angular/src/app/features/products/product-list/product-list.ts` — **reference** for `selectedProducts` signal pattern

---

## Verification

1. **Unit test:** `BulkPermanentDeleteProductsCommandValidator` — test max 100 IDs, no duplicates, no empty list
2. **Integration test:** Bulk delete 3 products → verify all soft-deleted, all images cleared, S3 called with correct keys
3. **S3 chunking test:** Mock 300 image keys → verify 2 `DeleteObjectsAsync` calls made (250 + 50)
4. **Frontend manual test:**
   - Select 3 products → "Delete Selected" → confirm → verify table reloads with products removed
   - Select all on page → verify header checkbox works
   - Page change → verify selection clears (lazy-loaded table limitation)
5. **Edge case:** Select product, another user restores it before bulk delete → backend returns error (product not in trash)
6. **Build:** `dotnet build` backend, `ng build` frontend — no errors
7. **NSwag:** Regenerate client, verify new method

---

## Decisions

- **POST vs DELETE for bulk endpoint:** POST — some proxies/CDNs strip body from DELETE requests, and we need a JSON body with IDs
- **Fail-fast vs partial success:** Fail-fast — if any requested product is not in trash, reject entire operation. Prevents confusing partial states.
- **S3 chunk size:** 250 image keys (= 1000 S3 objects) per chunk — exactly at AWS limit. Could use 200 for safety margin.
- **Max batch size:** 100 products — prevents abuse and keeps response time reasonable (~2-3 S3 chunks max)
- **Page-only selection:** PrimeNG header checkbox selects current page only (standard lazy table behavior). For "delete everything", use Empty Trash.

## Further Considerations

1. **Empty Trash feature:** Should "Empty Trash" (delete all without selection) be part of this implementation or a follow-up? Recommendation: Include as Phase 2 Step 2.5 — it reuses the same S3 chunking and retry logic, just queries all trashed products instead of specific IDs.

2. **Bulk Restore:** Same selection UI could power "Restore Selected" in the future. The selection infrastructure (checkboxes, selection bar) is reusable. Recommendation: Don't implement now, but keep the UI extensible.

3. **Background job for OrphanedS3Images:** The retry queue is populated but never consumed. This is a separate concern but becomes more important with bulk deletes generating more potential orphans. Recommendation: Track as separate task.
