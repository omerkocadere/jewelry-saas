# Transfer Request Improvements Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remove redundant `RequestedByUserId` field, add requester filter + columns to TransferList, redesign the detail dialog meta layout, add product thumbnails with preview in detail dialog, and enable image preview in the product-list table.

**Architecture:** Pure backend-then-frontend pipeline. Backend changes (entity, handlers, migration) → NSwag regeneration → Angular changes. All Angular changes are isolated to three components: `TransferList`, `TransferDetailDialog`, `ProductList`.

**Tech Stack:** .NET 10 / EF Core / C# 14 · Angular 22 · PrimeNG (`p-image`) · NSwag

---

## File Map

| File | Change |
|------|--------|
| `src/backend/Domain/Transfers/TransferRequest.cs` | Remove `RequestedByUserId` property |
| `src/backend/Application/Transfers/Create/CreateTransferRequestCommand.cs` | Remove manual `RequestedByUserId` assignment |
| `src/backend/Application/Transfers/GetList/GetTransferRequestsQuery.cs` | Use `CreatedBy`, add `RequestedByUserId` filter param |
| `src/backend/Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs` | Use `CreatedBy`, inject `ICloudFrontSigningService`, fetch `ImageKey` |
| `src/backend/Application/Transfers/Approve/ApproveTransferRequestCommand.cs` | Use `CreatedBy` for notification routing |
| `src/backend/Application/Transfers/Reject/RejectTransferRequestCommand.cs` | Use `CreatedBy` for notification routing |
| `src/backend/Application/Transfers/Common/TransferRequestDetailDto.cs` | Add `ThumbnailUrl` + `PreviewUrl` to `TransferRequestItemDto` |
| `src/backend/Infrastructure/Data/Migrations/` | New migration dropping `RequestedByUserId` column |
| `src/angular/src/app/features/transfers/transfer-list/transfer-list.ts` | Add `requestedByUserId` filter form control |
| `src/angular/src/app/features/transfers/transfer-list/transfer-list.html` | Add requester/reviewer columns, add `UserAutocomplete` filter |
| `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.html` | Redesign meta grid, add thumbnail column with `p-image` |
| `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.ts` | Add `ImageModule` + `RouterLink` imports |
| `src/angular/src/app/features/products/product-list/product-list.html` | Replace `<img>` with `p-image [preview]` in table row |
| `src/angular/src/app/features/products/product-list/product-list.ts` | Add `ImageModule` import |
| `src/angular/src/app/core/api/api-client.ts` | Regenerated — do not edit manually |

---

## Task 1: Remove `RequestedByUserId` from Domain Entity

**Files:**
- Modify: `src/backend/Domain/Transfers/TransferRequest.cs`

- [ ] **Step 1: Remove the field**

Replace the current content of `TransferRequest.cs`:

```csharp
namespace KuyumSmart.Domain.Transfers;

public class TransferRequest : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int SourceStoreId { get; set; }
    public int TargetStoreId { get; set; }
    // RequestedByUserId removed — CreatedBy (from BaseAuditableEntity) is identical.
    // The audit interceptor sets CreatedBy to the authenticated user's ID on save,
    // which is always the requester. Use CreatedBy!.Value wherever the requester ID is needed.
    public TransferRequestStatus Status { get; set; } = TransferRequestStatus.Pending;
    public string? Description { get; set; }
    public int? ReviewedByUserId { get; set; }
    public string? ReviewNote { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }

    public virtual ICollection<TransferRequestItem> Items { get; set; } = [];
}
```

- [ ] **Step 2: Update `CreateTransferRequestCommand.cs` — remove explicit assignment**

In `src/backend/Application/Transfers/Create/CreateTransferRequestCommand.cs`, find the `TransferRequest` object initializer (around line 73) and remove the `RequestedByUserId = currentUser.UserId!.Value,` line:

```csharp
var transferRequest = new TransferRequest
{
    SourceStoreId = sourceStoreId,
    TargetStoreId = request.TargetStoreId,
    Status = TransferRequestStatus.Pending,
    Description = request.Description,
    Items = [.. products.Select(p => new TransferRequestItem { ProductId = p.Id, ProductCode = p.Code })],
};
```

- [ ] **Step 3: Update `ApproveTransferRequestCommand.cs` — use `CreatedBy`**

In `src/backend/Application/Transfers/Approve/ApproveTransferRequestCommand.cs`, replace the two occurrences of `transferRequest.RequestedByUserId` with `transferRequest.CreatedBy!.Value`:

```csharp
// Line ~59 — Notification creation
var notification = new Notification
{
    TenantId = currentUser.TenantId!.Value,
    RecipientUserId = transferRequest.CreatedBy!.Value,
    ReferenceId = transferRequest.Id,
    Type = NotificationType.TransferRequestApproved,
    Payload = payload,
};
dbContext.Notifications.Add(notification);

await dbContext.SaveChangesAsync(cancellationToken);

// Line ~68 — SSE publish
notificationEventBus.Publish(transferRequest.CreatedBy!.Value,
    new NotificationSseEvent(notification.Id, NotificationType.TransferRequestApproved, notification.ReferenceId, payload));
```

- [ ] **Step 4: Update `RejectTransferRequestCommand.cs` — use `CreatedBy`**

In `src/backend/Application/Transfers/Reject/RejectTransferRequestCommand.cs`, same two replacements:

```csharp
// Line ~49 — Notification creation
var notification = new Notification
{
    TenantId = currentUser.TenantId!.Value,
    RecipientUserId = transferRequest.CreatedBy!.Value,
    ReferenceId = transferRequest.Id,
    Type = NotificationType.TransferRequestRejected,
    Payload = payload,
};
dbContext.Notifications.Add(notification);

await dbContext.SaveChangesAsync(cancellationToken);

// Line ~58 — SSE publish
notificationEventBus.Publish(transferRequest.CreatedBy!.Value,
    new NotificationSseEvent(notification.Id, NotificationType.TransferRequestRejected, notification.ReferenceId, payload));
```

- [ ] **Step 5: Update `GetTransferRequestDetailQuery.cs` — use `CreatedBy`**

In `src/backend/Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs`, replace the two occurrences of `transferRequest.RequestedByUserId`:

```csharp
// Line ~45 — user ID collection for batch lookup
var userIds = new[] { transferRequest.CreatedBy, transferRequest.ReviewedByUserId }
    .Where(id => id.HasValue)
    .Select(id => id!.Value)
    .Distinct()
    .ToList();

// Line ~66 — requester name resolution
userNames.TryGetValue(transferRequest.CreatedBy!.Value, out var requester);
```

- [ ] **Step 6: Update `GetTransferRequestsQuery.cs` — use `CreatedBy`**

In `src/backend/Application/Transfers/GetList/GetTransferRequestsQuery.cs`, replace the `RequestedByUserId` reference in the user ID collection (line ~71):

```csharp
var userIds = paged.Items
    .SelectMany(x => new int?[] { x.CreatedBy, x.ReviewedByUserId })
    .Where(id => id.HasValue)
    .Select(id => id!.Value)
    .Distinct()
    .ToList();
```

And the requester name resolution (line ~99):

```csharp
userNames.TryGetValue(x.CreatedBy!.Value, out var requester);
```

- [ ] **Step 7: Verify the project builds**

```powershell
cd src/backend/Api && dotnet build
```

Expected: Build succeeded, 0 errors.

- [ ] **Step 8: Add migration**

Run from the repo root:

```powershell
dotnet ef migrations add RemoveTransferRequestRequestedByUserId --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
```

Expected: A new migration file created in `src/backend/Infrastructure/Data/Migrations/`. Open it and confirm the `Down` contains `migrationBuilder.AddColumn<int>("RequestedByUserId", ...)` and `Up` contains `migrationBuilder.DropColumn("RequestedByUserId", "TransferRequests")`.

- [ ] **Step 9: Apply migration**

```powershell
dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
```

Expected: `Done.`

---

## Task 2: Add `RequestedByUserId` Filter to `GetTransferRequestsQuery`

**Files:**
- Modify: `src/backend/Application/Transfers/GetList/GetTransferRequestsQuery.cs`

> Note: The entity field `RequestedByUserId` was removed in Task 1. The *filter parameter* below is named `RequestedByUserId` for API clarity — it filters on the `CreatedBy` column internally.

- [ ] **Step 1: Add the filter property and update the cache key**

Replace the record and cache key in `GetTransferRequestsQuery.cs`:

```csharp
public sealed record GetTransferRequestsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<TransferRequestSummaryDto>>,
        ITenantScoped,
        ICacheableQuery
{
    public TransferRequestStatus? Status { get; init; }
    public int? SourceStoreId { get; init; }
    public int? TargetStoreId { get; init; }
    public DateTimeOffset? CreatedAfter { get; init; }
    public DateTimeOffset? CreatedBefore { get; init; }
    // Filter on CreatedBy (the requester) — named RequestedByUserId for API clarity
    public int? RequestedByUserId { get; init; }

    string ICacheableQuery.CacheKey =>
        $"GetTransferRequestsQuery:{Status}:{SourceStoreId}:{TargetStoreId}:{CreatedAfter:O}:{CreatedBefore:O}:{RequestedByUserId}:{PageNumberValue}:{PageSizeValue}:{OrderBy}:{SearchTerm}";

    TimeSpan? ICacheableQuery.Expiration => TimeSpan.FromMinutes(5);

    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.TransferRequests];
}
```

- [ ] **Step 2: Add the `.WhereIf` clause to the handler**

In the same file, in `GetTransferRequestsQueryHandler.Handle`, add the filter after the existing `.WhereIf` calls:

```csharp
query = query
    .WhereIf(request.Status, x => x.Status == request.Status!.Value)
    .WhereIf(request.SourceStoreId, x => x.SourceStoreId == request.SourceStoreId!.Value)
    .WhereIf(request.TargetStoreId, x => x.TargetStoreId == request.TargetStoreId!.Value)
    .WhereIf(request.CreatedAfter, x => x.Created >= request.CreatedAfter!.Value)
    .WhereIf(request.CreatedBefore, x => x.Created <= request.CreatedBefore!.Value)
    .WhereIf(request.RequestedByUserId, x => x.CreatedBy == request.RequestedByUserId!.Value)
    .WhereIf(
        request.SearchTerm,
        x => x.Description != null && x.Description.Contains(request.SearchTerm!)
    );
```

- [ ] **Step 3: Build to confirm no errors**

```powershell
cd src/backend/Api && dotnet build
```

Expected: Build succeeded, 0 errors.

---

## Task 3: Add Thumbnails to `TransferRequestItemDto`

**Files:**
- Modify: `src/backend/Application/Transfers/Common/TransferRequestDetailDto.cs`
- Modify: `src/backend/Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs`

- [ ] **Step 1: Update `TransferRequestItemDto`**

Replace the record in `TransferRequestDetailDto.cs`:

```csharp
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public record TransferRequestItemDto(
    int ProductId,
    string ProductCode,
    string? ProductName,
    string? ThumbnailUrl,
    string? PreviewUrl
);

public record TransferRequestDetailDto(
    int Id,
    TransferRequestStatus Status,
    int SourceStoreId,
    string SourceStoreName,
    int TargetStoreId,
    string TargetStoreName,
    int ProductCount,
    string? Description,
    string RequestedByFullName,
    DateTimeOffset Created,
    DateTimeOffset? ReviewedAt,
    string? ReviewedByFullName,
    string? ReviewNote,
    IReadOnlyList<TransferRequestItemDto> Items
);
```

- [ ] **Step 2: Inject `ICloudFrontSigningService` and fetch `ImageKey` in the handler**

In `GetTransferRequestDetailQuery.cs`, add `ICloudFrontSigningService cfSigningService` to the handler constructor:

```csharp
internal sealed class GetTransferRequestDetailQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetTransferRequestDetailQuery, TransferRequestDetailDto>
```

- [ ] **Step 3: Extend the product lookup to include `ImageKey`**

Replace the product name lookup block (lines ~57-62) with:

```csharp
// Resolve product names and image keys for items
var productIds = transferRequest.Items.Select(i => i.ProductId).ToList();
var productData = await dbContext.Products
    .AsNoTracking()
    .Where(p => productIds.Contains(p.Id))
    .Select(p => new { p.Id, p.ProductName, p.ImageKey })
    .ToDictionaryAsync(p => p.Id, p => new { p.ProductName, p.ImageKey }, cancellationToken);
```

- [ ] **Step 4: Update the item projection to generate signed URLs**

Replace the item projection block:

```csharp
var items = transferRequest.Items
    .Select(i =>
    {
        productData.TryGetValue(i.ProductId, out var product);
        string? thumbnailUrl = null;
        string? previewUrl = null;
        if (!string.IsNullOrEmpty(product?.ImageKey))
        {
            var urls = cfSigningService.GetSignedImageUrls(product.ImageKey);
            thumbnailUrl = urls.Small;
            previewUrl = urls.Medium;
        }
        return new TransferRequestItemDto(i.ProductId, i.ProductCode, product?.ProductName, thumbnailUrl, previewUrl);
    })
    .ToList();
```

Also rename the old `productNames` variable reference to `productData` in the DTO construction — the `items` variable is now built above and passed directly.

- [ ] **Step 5: Build to confirm no errors**

```powershell
cd src/backend/Api && dotnet build
```

Expected: Build succeeded, 0 errors.

---

## Task 4: Regenerate NSwag Client

> Run backend in Terminal 1, NSwag in Terminal 2.

- [ ] **Step 1: Start the backend (Terminal 1)**

```powershell
cd src/backend/Api && dotnet run
```

Wait until `Now listening on: http://localhost:5122` appears.

- [ ] **Step 2: Regenerate the client (Terminal 2)**

```powershell
cd src/angular && npm run nswag
```

Expected: `api-client.ts regenerated successfully` (or similar). The file `src/angular/src/app/core/api/api-client.ts` is updated.

- [ ] **Step 3: Verify new fields in the generated client**

Open `src/angular/src/app/core/api/api-client.ts` and confirm:
- `TransferRequestItemDto` has `thumbnailUrl?: string | null` and `previewUrl?: string | null`
- `getTransferRequests(...)` has a `requestedByUserId?: number` parameter

- [ ] **Step 4: Stop the backend** (Ctrl+C in Terminal 1)

---

## Task 5: TransferList — Requester/Reviewer Columns + Filter

**Files:**
- Modify: `src/angular/src/app/features/transfers/transfer-list/transfer-list.ts`
- Modify: `src/angular/src/app/features/transfers/transfer-list/transfer-list.html`

- [ ] **Step 1: Add `requestedByUserId` control and `UserAutocomplete` import to `transfer-list.ts`**

Add `UserAutocomplete` to imports array and add the form control:

```typescript
import { UserAutocomplete } from '@shared/components/user-autocomplete/user-autocomplete';

// In imports array:
imports: [
  // ... existing imports
  UserAutocomplete,
],

// In filterForm:
readonly filterForm = new FormGroup({
  status: new FormControl<TransferRequestStatus | null>(null),
  sourceStoreId: new FormControl<number | null>(null),
  targetStoreId: new FormControl<number | null>(null),
  createdAtRange: new FormControl<Date[] | null>(null),
  requestedByUserId: new FormControl<number | null>(null),
});
```

- [ ] **Step 2: Pass `requestedByUserId` to `connectSource`**

Update the `connectSource` call in the constructor:

```typescript
this.table.withFilter(this.filterForm).connectSource((f, args) => {
  const created = DateRangeBinding.formatPair(f.createdAtRange);
  return this.client.getTransferRequests(
    f.status ?? undefined,
    f.sourceStoreId ?? undefined,
    f.targetStoreId ?? undefined,
    created?.after,
    created?.before,
    f.requestedByUserId ?? undefined,
    ...args,
  );
});
```

> Note: Check the NSwag-generated method signature for `getTransferRequests` to confirm parameter order after regeneration. Parameters follow the query class property order.

- [ ] **Step 3: Add the `UserAutocomplete` filter to `transfer-list.html`**

Inside the filter `<form>`, the `grid` currently has 4 columns. Add a 5th filter after the datepicker:

```html
<app-user-autocomplete
  formControlName="requestedByUserId"
  [placeholder]="t('transferRequest.requestedByFilter')"
  appendTo="body"
  class="w-full"
/>
```

Also change the grid to `md:grid-cols-5` (or keep 4 and put it on the next row — your call; 5 is cleaner here since all filters fit one row on desktop):

```html
<div class="grid grid-cols-1 gap-2 sm:grid-cols-2 md:grid-cols-5">
```

- [ ] **Step 4: Add requester and reviewer columns to the table**

In `transfer-list.html`, add two `<th>` headers after the status header:

```html
<th scope="col">{{ t('transferRequest.requestedBy') }}</th>
<th scope="col">{{ t('transferRequest.reviewedBy') }}</th>
```

Update colspan on the empty template from `6` to `8`.

Add the corresponding `<td>` cells in the body row (after the status `<td>`):

```html
<td>{{ row.requestedByFullName || '—' }}</td>
<td>{{ row.reviewedByFullName || '—' }}</td>
```

- [ ] **Step 5: Add missing i18n key**

Open `src/angular/public/assets/i18n/tr-TR.json`, `en-US.json`, and `de-DE.json`. Add under the `transferRequest` section:

```json
"requestedByFilter": "Talep Eden"
```
```json
"requestedByFilter": "Requested By"
```
```json
"requestedByFilter": "Angefordert von"
```

(`transferRequest.requestedBy` already exists for the column label — only the filter placeholder is new.)

- [ ] **Step 6: Verify Angular compiles**

```powershell
cd src/angular && npx ng build --configuration development 2>&1 | Select-String -Pattern "error TS|ERROR"
```

Expected: No output (zero errors).

---

## Task 6: TransferDetailDialog — Meta Layout Redesign

**Files:**
- Modify: `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.html`

- [ ] **Step 1: Replace the conditional meta grid with a fixed 2-column grid**

Replace the entire `<div class="grid grid-cols-2 ...">` block (lines 11–52) with:

```html
<div class="grid grid-cols-2 gap-x-6 gap-y-2 text-sm">
  <div>
    <span class="text-surface-500">{{ t('transferRequest.sourceStore') }}:</span>
    {{ d.sourceStoreName }}
  </div>
  <div>
    <span class="text-surface-500">{{ t('transferRequest.targetStore') }}:</span>
    {{ d.targetStoreName }}
  </div>
  <div>
    <span class="text-surface-500">{{ t('transferRequest.requestedBy') }}:</span>
    {{ d.requestedByFullName || '—' }}
  </div>
  <div>
    <span class="text-surface-500">{{ t('transferRequest.reviewedBy') }}:</span>
    {{ d.reviewedByFullName || '—' }}
  </div>
  <div>
    <span class="text-surface-500">{{ t('transferRequest.createdAt') }}:</span>
    {{ d.created | date: 'dd.MM.yyyy HH:mm' }}
  </div>
  <div>
    <span class="text-surface-500">{{ t('transferRequest.reviewedAt') }}:</span>
    {{ d.reviewedAt ? (d.reviewedAt | date: 'dd.MM.yyyy HH:mm') : '—' }}
  </div>
  @if (d.description) {
    <div class="col-span-2">
      <span class="text-surface-500">{{ t('transferRequest.descriptionLabel') }}:</span>
      {{ d.description }}
    </div>
  }
  @if (d.reviewNote) {
    <div class="col-span-2">
      <span class="text-surface-500">{{ t('transferRequest.reviewNote') }}:</span>
      {{ d.reviewNote }}
    </div>
  }
</div>
```

- [ ] **Step 2: Verify Angular compiles**

```powershell
cd src/angular && npx ng build --configuration development 2>&1 | Select-String -Pattern "error TS|ERROR"
```

Expected: No output.

---

## Task 7: TransferDetailDialog — Product Thumbnails + Preview + RouterLink

**Files:**
- Modify: `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.ts`
- Modify: `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.html`

- [ ] **Step 1: Add `ImageModule` and `RouterLink` to `transfer-detail-dialog.ts`**

```typescript
import { ImageModule } from 'primeng/image';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-transfer-detail-dialog',
  imports: [
    DialogModule,
    ButtonModule,
    TableModule,
    TagModule,
    DatePipe,
    TextareaModule,
    FormsModule,
    ImageModule,
    RouterLink,
  ],
  templateUrl: './transfer-detail-dialog.html',
})
```

- [ ] **Step 2: Update the items table in `transfer-detail-dialog.html`**

Replace the `<p-table>` block for items:

```html
<p-table [value]="d.items" size="small">
  <ng-template pTemplate="header">
    <tr>
      <th style="width: 3rem"></th>
      <th>{{ t('transferRequest.productCode') }}</th>
      <th>{{ t('transferRequest.productName') }}</th>
    </tr>
  </ng-template>
  <ng-template pTemplate="body" let-item>
    <tr
      [routerLink]="['/products']"
      [queryParams]="{ searchTerm: item.productCode }"
      class="cursor-pointer"
    >
      <td (click)="$event.stopPropagation()">
        @if (item.thumbnailUrl) {
          <p-image
            [src]="item.thumbnailUrl"
            [previewImageSrc]="item.previewUrl ?? item.thumbnailUrl"
            [preview]="true"
            imageClass="w-8 h-8 object-cover rounded"
          />
        } @else {
          <div class="w-8 h-8 bg-surface-100 border border-surface-200 rounded flex items-center justify-center">
            <i class="pi pi-image text-surface-400 text-xs"></i>
          </div>
        }
      </td>
      <td class="font-mono font-semibold">{{ item.productCode }}</td>
      <td>{{ item.productName ?? '—' }}</td>
    </tr>
  </ng-template>
</p-table>
```

> The `(click)="$event.stopPropagation()"` on the image cell prevents the row's `routerLink` from firing when the user clicks the image to open the preview overlay.

- [ ] **Step 3: Verify Angular compiles**

```powershell
cd src/angular && npx ng build --configuration development 2>&1 | Select-String -Pattern "error TS|ERROR"
```

Expected: No output.

---

## Task 8: ProductList Table — Replace `<img>` with `p-image [preview]`

**Files:**
- Modify: `src/angular/src/app/features/products/product-list/product-list.ts`
- Modify: `src/angular/src/app/features/products/product-list/product-list.html`

- [ ] **Step 1: Add `ImageModule` import to `product-list.ts`**

```typescript
import { ImageModule } from 'primeng/image';

// Add to imports array:
imports: [
  // ... existing imports
  ImageModule,
],
```

- [ ] **Step 2: Replace `<img>` with `p-image` in the table row**

In `product-list.html`, find the table row thumbnail block (around line 613):

```html
@if (product.mainImage?.smallUrl; as imgUrl) {
  <img [src]="imgUrl" [alt]="product.code" class="w-12 h-12 object-cover rounded" />
} @else {
  <div
    class="w-12 h-12 bg-surface-100 border border-surface-200 rounded flex items-center justify-center"
  >
    <i class="pi pi-image text-surface-400"></i>
  </div>
}
```

Replace with:

```html
@if (product.mainImage?.smallUrl) {
  <p-image
    [src]="product.mainImage!.smallUrl!"
    [previewImageSrc]="product.mainImage!.mediumUrl ?? product.mainImage!.smallUrl!"
    [preview]="true"
    imageClass="w-12 h-12 object-cover rounded"
    (click)="$event.stopPropagation()"
  />
} @else {
  <div
    class="w-12 h-12 bg-surface-100 border border-surface-200 rounded flex items-center justify-center"
  >
    <i class="pi pi-image text-surface-400"></i>
  </div>
}
```

> `(click)="$event.stopPropagation()"` prevents the product detail sidebar from opening when the user clicks the image to open the preview. The product row itself handles click-to-open-detail elsewhere.

- [ ] **Step 3: Verify Angular compiles**

```powershell
cd src/angular && npx ng build --configuration development 2>&1 | Select-String -Pattern "error TS|ERROR"
```

Expected: No output.

---

## Self-Review Checklist

- [x] **Spec coverage:** All 5 spec sections have corresponding tasks (Task 1 = remove field, Task 2 = filter, Task 3 = thumbnails, Tasks 5-7 = frontend, Task 8 = product-list)
- [x] **Placeholder scan:** No TBD/TODO. All code blocks are complete.
- [x] **Type consistency:** `TransferRequestItemDto` gains `ThumbnailUrl` + `PreviewUrl` in Task 3 and is referenced as `item.thumbnailUrl`/`item.previewUrl` in Task 7 (camelCase matches NSwag conventions).
- [x] **`CreatedBy` nullability:** All uses of `CreatedBy!.Value` are safe — the audit interceptor guarantees it is set for any authenticated operation that creates a `TransferRequest`.
- [x] **`productData` rename:** Task 3 Step 4 notes that `productNames` references must be renamed to `productData` when updating the handler — the variable is only used in the item projection which is fully rewritten.
- [x] **`getTransferRequests` param order warning:** Task 5 Step 2 notes to verify NSwag param order after regeneration.
