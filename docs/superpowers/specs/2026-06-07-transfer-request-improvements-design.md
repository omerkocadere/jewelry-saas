# Transfer Request Improvements — Design Spec

**Date:** 2026-06-07  
**Scope:** Transfer request system UX and data model improvements  

---

## 1. Remove Redundant `RequestedByUserId` Field

### Problem
`TransferRequest` has a `RequestedByUserId` (int, non-nullable) field that always equals `CreatedBy` (int?, from `BaseAuditableEntity`), which is set by the audit interceptor on save. Two columns always holding the same value is unnecessary redundancy.

### Decision
Remove `RequestedByUserId`. Use `CreatedBy!.Value` wherever the requester's user ID is needed. The audit interceptor guarantees `CreatedBy` is set for all authenticated operations.

### Files to Change (Backend)
- `Domain/Transfers/TransferRequest.cs` — remove field
- `Application/Transfers/Create/CreateTransferRequestCommand.cs` — remove explicit assignment `RequestedByUserId = currentUser.UserId`
- `Application/Transfers/GetList/GetTransferRequestsQuery.cs` — replace `x.RequestedByUserId` with `x.CreatedBy!.Value`
- `Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs` — replace `x.RequestedByUserId` with `x.CreatedBy!.Value`
- `Application/Transfers/Approve/ApproveTransferRequestCommand.cs` — replace notification target lookup from `RequestedByUserId` to `CreatedBy!.Value`
- `Application/Transfers/Reject/RejectTransferRequestCommand.cs` — same as Approve
- `Infrastructure/Data/Configurations/TransferRequestConfiguration.cs` — remove field config if present
- New migration: drop `RequestedByUserId` column

---

## 2. Add Requester and Reviewer Columns to TransferList Table

### Decision
The `TransferRequestSummaryDto` already contains `RequestedByFullName` and `ReviewedByFullName`. They just need to be rendered in the table.

Two new columns added after `Status`:
- **Talep Eden** (`requestedByFullName`)
- **İnceleyen** (`reviewedByFullName`, shows `—` when null)

### Multi-Select Filter for Requester
A `p-multiSelect` filter added to the filter panel allowing filtering by requester user IDs.

**Backend change:** Add `RequestedByUserIds: int[]?` to `GetTransferRequestsQuery`. Filter maps to `WHERE CreatedBy IN (...)`. Cache key updated to include the new param.

**Frontend:** Multi-select uses the tenant's user list from `LookupData` (or a dedicated user lookup). Bound as `requestedByUserIds: FormControl<number[] | null>`.

---

## 3. TransferDetailDialog — Meta Info Layout Redesign

### Problem
Current layout conditionally hides reviewer and review date fields when null, causing the grid to shift depending on transfer state. This makes the layout inconsistent.

### Decision
Always show all 6 meta fields in a fixed 2-column grid. Use `—` when a value is absent.

```
Kaynak Mağaza: Şube2            | Hedef Mağaza: Topaloğlu
Talep Eden: Yusuf Öztürk        | İnceleyen: —
Tarih: 06.06.2026 15:55         | İnceleme Tarihi: —
```

Remove all `@if` wrappers around reviewer/reviewed-at. Description and reviewNote remain conditionally shown (they are optional long-text fields, not key-value metadata).

---

## 4. TransferDetailDialog — Product Thumbnails and Image Preview

### Backend Changes
In `GetTransferRequestDetailQuery`, extend the product lookup to also fetch `ImageKey`:

```csharp
.Select(p => new { p.Id, p.ProductName, p.ImageKey })
```

Inject `ICloudFrontSigningService` into the handler. For each item:
- `ThumbnailUrl` = `GetSignedImageUrls(imageKey).Small` (if `ImageKey` is not null)
- `PreviewUrl` = `GetSignedImageUrls(imageKey).Medium`

Add to `TransferRequestItemDto`:
```csharp
public record TransferRequestItemDto(
    int ProductId,
    string ProductCode,
    string? ProductName,
    string? ThumbnailUrl,
    string? PreviewUrl
);
```

### Frontend Changes
In the items table of `TransferDetailDialog`:
- Add a thumbnail column (first column, 40px wide)
- Use `p-image [src]="item.thumbnailUrl" [previewImageSrc]="item.previewUrl" [preview]="true"` when URL exists; show placeholder icon when null
- Make each product row a `RouterLink` to `/products?searchTerm={item.productCode}` so the product list opens pre-filtered to that code
- Stop-propagation not needed (row click and image preview are separate interactions)

Import: `ImageModule` from `primeng/image` in `TransferDetailDialog`.

---

## 5. Product-List Table — Image Preview

### Problem
The product-list table already shows `mainImage.smallUrl` as a plain `<img>` tag. Clicking it does nothing.

### Decision
Replace the `<img>` with `p-image [preview]="true"`:
- `[src]` = `mainImage.smallUrl`
- `[previewImageSrc]` = `mainImage.mediumUrl` (falls back to `largeUrl` if null)
- `(click)` propagation stopped so clicking the image doesn't open the product detail sidebar

Frontend-only change — no backend work needed (`MediumUrl` is already populated in the list query for grid-card view).

Import: `ImageModule` from `primeng/image` in `ProductList`.

---

## Implementation Order

1. Backend: Remove `RequestedByUserId`, add migration, update all handler references
2. Backend: Add `RequestedByUserIds` filter to `GetTransferRequestsQuery`
3. Backend: Add `ThumbnailUrl`/`PreviewUrl` to `TransferRequestItemDto` and `GetTransferRequestDetailQuery`
4. Regenerate NSwag client
5. Frontend: TransferList — add requester/reviewer columns + multi-select filter
6. Frontend: TransferDetailDialog — meta layout redesign
7. Frontend: TransferDetailDialog — thumbnail + preview + product link
8. Frontend: ProductList — replace `<img>` with `p-image [preview]`

---

## Out of Scope
- `TransferRequestItem.ProductCode` remains (intentional point-in-time snapshot — correct design)
- No changes to approval/rejection workflow logic
- No changes to SSE notification delivery
