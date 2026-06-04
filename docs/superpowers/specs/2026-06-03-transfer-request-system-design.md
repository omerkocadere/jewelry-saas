# Transfer Request System — Design Spec

**Date:** 2026-06-03  
**Status:** Approved for implementation

---

## Context

KuyumSmart currently supports instant bulk product moves between stores via `BulkMoveProductsToStore`. This design replaces the immediate-transfer flow with an **approval workflow**: a requester creates a transfer request, the target store's TenantAdmin or StockOfficer reviews it, and only upon approval are the products actually moved. Notifications are delivered in real-time via SSE and persisted in the database for offline users.

---

## Scope

1. Role-gated transfer initiation (TenantAdmin + StockOfficer only)
2. Transfer request approval workflow (Pending → Approved/Rejected)
3. Real-time SSE notifications + DB persistence (notification bell in navbar)
4. Transfer history page (`/transfers`) with rich filtering
5. Description field on transfer requests

---

## 1. Domain Layer

### New Entities

#### `TransferRequest` — `src/backend/Domain/Transfers/TransferRequest.cs`
- Inherits `FullAuditableEntity<int>`, implements `ITenantEntity`
- Fields: `TenantId`, `SourceStoreId`, `TargetStoreId`, `RequestedByUserId` (string), `Status` (enum), `Description?` (string, max 500), `ReviewedByUserId?` (string), `ReviewNote?` (string, max 500), `ReviewedAt?` (DateTimeOffset)
- Navigation: `ICollection<TransferRequestItem> Items`

#### `TransferRequestItem` — `src/backend/Domain/Transfers/TransferRequestItem.cs`
- Inherits `BaseEntity<int>`
- Fields: `TransferRequestId`, `ProductId`, `ProductCode` (snapshot, string)

#### `Notification` — `src/backend/Domain/Notifications/Notification.cs`
- Inherits `BaseAuditableEntity<int>`, implements `ITenantEntity`
- Fields: `TenantId`, `UserId` (string), `Type` (enum), `Payload` (string, JSON), `IsRead` (bool, default false), `ReadAt?` (DateTimeOffset)

#### `TransferRequestStatus` enum
```csharp
public enum TransferRequestStatus { Pending, Approved, Rejected }
```

#### `NotificationType` enum
```csharp
public enum NotificationType { TransferRequestCreated, TransferRequestApproved, TransferRequestRejected }
```

### Error Files
- `src/backend/Domain/Transfers/TransferRequestErrors.cs`
- `src/backend/Domain/Notifications/NotificationErrors.cs`

---

## 2. Infrastructure Layer

### EF Configurations

**`TransferRequestConfiguration`** — `src/backend/Infrastructure/Data/Configurations/TransferRequestConfiguration.cs`
- Index: `(TenantId, Status)` for fast pending list queries
- Index: `(TenantId, SourceStoreId)`
- Index: `(TenantId, TargetStoreId)`
- `Description`: `HasMaxLength(500).IsRequired(false)`
- `ReviewNote`: `HasMaxLength(500).IsRequired(false)`

**`TransferRequestItemConfiguration`** — `src/backend/Infrastructure/Data/Configurations/TransferRequestItemConfiguration.cs`
- FK to `TransferRequest` with cascade delete
- `ProductCode`: `HasMaxLength(50)`
- Index: `(TransferRequestId)`

**`NotificationConfiguration`** — `src/backend/Infrastructure/Data/Configurations/NotificationConfiguration.cs`
- Index: `(UserId, IsRead)` for unread badge count
- Index: `(TenantId, UserId)`
- `Payload`: `HasMaxLength(2000)`

### SSE Notification Service

**Interface** — `src/backend/Application/Common/Interfaces/INotificationService.cs`
```csharp
public interface INotificationService
{
    void Subscribe(string userId, IServerSentEventWriter writer);
    void Unsubscribe(string userId);
    Task SendAsync(string userId, NotificationEvent evt, CancellationToken ct = default);
}
```

**Implementation** — `src/backend/Infrastructure/Notifications/NotificationService.cs`
- Singleton; thread-safe dictionary `ConcurrentDictionary<string, IServerSentEventWriter>`
- `SendAsync`: writes to live channel if connected; always writes to DB via `IApplicationDbContext` scope for offline persistence
- Modeled after existing `QrScanEventBus` pattern

### IApplicationDbContext additions
```csharp
DbSet<TransferRequest> TransferRequests { get; }
DbSet<TransferRequestItem> TransferRequestItems { get; }
DbSet<Notification> Notifications { get; }
```

### Migration
Name: `AddTransferRequestsAndNotifications`

---

## 3. Application Layer

### Cache Tags
Add to `Application/Common/CacheTags.cs`:
```csharp
public const string TransferRequests = "transfer-requests";
```

### New Policy
Add to `Api/SecurityExtensions.cs`:
```csharp
public const string TransferInitiatorPolicy = "TransferInitiator"; // TenantAdmin + StockOfficer
```

### CQRS — Transfers

#### `CreateTransferRequestCommand`
- **File:** `Application/Transfers/Create/CreateTransferRequestCommand.cs`
- **Record:** `(int TargetStoreId, IReadOnlyList<int> ProductIds, string? Description)`
- **Interfaces:** `ICommand<int>`, `ITenantScoped`, `ICacheInvalidating`
- **Handler logic:**
  1. If current user is `StockOfficer`: assert `SourceStoreId = currentUser.StoreId` (from claims, never from client)
  2. If current user is `TenantAdmin`: derive `SourceStoreId` from products' current store (all products must share the same source store; reject if mixed)
  3. Validate `TargetStoreId != SourceStoreId`
  4. Validate all products exist in tenant, none is `Deleted` or `Sold`
  5. Create `TransferRequest` with `Status = Pending`
  6. Create `TransferRequestItem` per product (snapshot `ProductCode`)
  7. Notify target recipients: query `UserManager` for users with `TenantAdmin` role (all of them) + users with `StockOfficer` role whose `StoreId` claim equals `TargetStoreId`. For each recipient → `INotificationService.SendAsync`
  8. Persist `Notification` rows for all target recipients (even if they are currently online)
- **Cache invalidation tags:** `CacheTags.TransferRequests`
- **Validator file:** `CreateTransferRequestCommandValidator.cs`
  - Max 100 product IDs, no duplicates, `TargetStoreId > 0`, Description max 500 chars

#### `ApproveTransferRequestCommand`
- **File:** `Application/Transfers/Approve/ApproveTransferRequestCommand.cs`
- **Record:** `(int TransferRequestId, string? ReviewNote)`
- **Interfaces:** `ICommand`, `ITenantScoped`, `ICacheInvalidating`
- **Handler logic:**
  1. Load `TransferRequest` with `Items` (must be `Pending`, within tenant)
  2. Authorization check: if `StockOfficer`, assert `currentUser.StoreId == request.TargetStoreId`
  3. Collect `ProductId`s from items; load products
  4. Move products: update `StoreId = TargetStoreId` for each (reuses same logic as `BulkMoveProductsToStoreCommandHandler`)
  5. Set `Status = Approved`, `ReviewedByUserId`, `ReviewedAt`, `ReviewNote`
  6. Notify requester: `INotificationService.SendAsync(requestedByUserId, approved event)`
  7. Persist `Notification` for requester
- **Cache invalidation tags:** `CacheTags.TransferRequests`, `CacheTags.TenantReport`

#### `RejectTransferRequestCommand`
- **File:** `Application/Transfers/Reject/RejectTransferRequestCommand.cs`
- **Record:** `(int TransferRequestId, string? ReviewNote)`
- **Interfaces:** `ICommand`, `ITenantScoped`, `ICacheInvalidating`
- **Handler logic:**
  1. Load request (must be `Pending`, within tenant)
  2. If `StockOfficer`: assert `currentUser.StoreId == request.TargetStoreId`
  3. Set `Status = Rejected`, `ReviewedByUserId`, `ReviewedAt`, `ReviewNote`
  4. Notify requester
  5. Persist `Notification`
- **Cache invalidation tags:** `CacheTags.TransferRequests`

#### `GetTransferRequestsQuery`
- **File:** `Application/Transfers/GetList/GetTransferRequestsQuery.cs`
- **Interfaces:** `IQuery<PagedList<TransferRequestSummaryDto>>`, `ITenantScoped`, `ICacheableQuery`
- **Filter params:** `Status?`, `SourceStoreId?`, `TargetStoreId?`, `CreatedAfter?`, `CreatedBefore?`, pagination + sort
- **StockOfficer restriction:** if current user is StockOfficer, automatically filter to `SourceStoreId == currentUser.StoreId OR TargetStoreId == currentUser.StoreId`
- Uses `WhereIf` extensions, `ProjectToPagedAsync`

#### `GetTransferRequestDetailQuery`
- **File:** `Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs`
- Returns `TransferRequestDetailDto` including `Items` list

#### `GetNotificationsQuery`
- **File:** `Application/Notifications/GetList/GetNotificationsQuery.cs`
- Returns `PagedList<NotificationDto>` for current user (filtered by `UserId`)

#### `MarkNotificationsReadCommand`
- **File:** `Application/Notifications/MarkRead/MarkNotificationsReadCommand.cs`
- Marks all unread as read for current user

### DTOs

**`TransferRequestSummaryDto`** — Id, Status, SourceStoreName, TargetStoreName, ProductCount, Description, Created, ReviewedAt, ReviewedByFullName

**`TransferRequestDetailDto`** — above + Items (`TransferRequestItemDto`: ProductId, ProductCode, ProductName), ReviewNote, RequestedByFullName

**`NotificationDto`** — Id, Type, Payload, IsRead, Created

---

## 4. API Layer

### `TransferRequests` endpoint group — `Api/Endpoints/TransferRequests.cs`

| Method | Route | Auth | Operation |
|--------|-------|------|-----------|
| POST | `/api/transfer-requests` | `TransferInitiatorPolicy` | Create |
| POST | `/api/transfer-requests/{id}/approve` | `TransferInitiatorPolicy` | Approve |
| POST | `/api/transfer-requests/{id}/reject` | `TransferInitiatorPolicy` | Reject |
| GET | `/api/transfer-requests` | `TransferInitiatorPolicy` | List (paginated) |
| GET | `/api/transfer-requests/{id}` | `TransferInitiatorPolicy` | Detail |

### `Notifications` endpoint group — `Api/Endpoints/Notifications.cs`

| Method | Route | Auth | Operation |
|--------|-------|------|-----------|
| GET | `/api/notifications` | `RequireAuthorization()` | List |
| POST | `/api/notifications/read-all` | `RequireAuthorization()` | Mark all read |
| GET | `/api/notifications/stream` | `RequireAuthorization()` | SSE stream |

### SSE Endpoint (`/api/notifications/stream`)
- Streams `text/event-stream`
- Registers user in `INotificationService` on connect, deregisters on disconnect/cancel
- No antiforgery (GET endpoint)

### `TransferInitiatorPolicy` definition
```csharp
options.AddPolicy(TransferInitiatorPolicy, p =>
    p.RequireRole(Roles.TenantAdmin, Roles.StockOfficer));
```

---

## 5. Frontend

### Core: `NotificationService` — `src/angular/src/app/core/services/notification.service.ts`
- Singleton; connects `EventSource` to `/api/notifications/stream` after login
- Reconnects automatically on disconnect (exponential backoff, max 30s)
- Exposes `notifications` signal updated on SSE push + initial load
- Loads initial unread notifications via `GetNotificationsQuery` on init
- Computed `unreadCount` signal

### Shared: `NotificationBell` — `src/angular/src/app/shared/components/notification-bell/`
- Shows bell icon with badge (`unreadCount`)
- Overlay panel lists last 10 notifications
- Click on item → navigate to `/transfers`
- "Mark all read" button → calls `MarkNotificationsReadCommand`
- Subscribes to `NotificationService`

### Layout
- Add `NotificationBell` to the existing navbar/shell template

### Feature: `transfers/` — `src/angular/src/app/features/transfers/`

#### `TransferRequestList` — `transfer-list/transfer-list.ts`
- `TableState<TransferRequestSummaryDto>` for lazy loading
- Filter form: `status`, `sourceStoreId`, `targetStoreId`, `createdAtRange`
- Columns: Date, Source Store, Target Store, Product Count, Status (tag), Description, Actions
- Actions: "Detail" (always), "Approve"/"Reject" (only for pending + authorized)
- Role check: approve/reject buttons visible only for TenantAdmin or StockOfficer of target store

#### `TransferRequestDetailDialog` — `transfer-detail-dialog/transfer-detail-dialog.ts`
- Shows product list (`TransferRequestItemDto[]`)
- Shows description, review note if applicable
- Approve/Reject buttons with `ReviewNote` input

#### Route — `features/transfers/routes.ts`
```typescript
{ path: 'transfers', loadComponent: ..., canActivate: [transferRoleGuard] }
```
Route guard: allows `TenantAdmin` or `StockOfficer` only.

#### Nav menu
Add "Transfer Talepleri" nav item (with icon) visible to TenantAdmin + StockOfficer.

### Updated: `ProductMoveDialog` — `product-move-dialog/`
- Rename dialog title/submit button to reflect "transfer request" semantics
- Add `description` field (textarea, max 500 chars)
- Filter out current store from target store list: `stores().filter(s => s.id !== currentStoreId)`
- On submit → call new `CreateTransferRequest` API (not `BulkMoveProductsToStore`)
- Role-based visibility: add `canInitiateTransfer()` computed on `SessionStore` (`isTenantAdmin() || isStockOfficer()`); product-list template shows Move button only when `canInitiateTransfer()` is true

### `SessionStore` additions
- `isStockOfficer()` computed (mirrors existing `isTenantAdmin()` pattern)

---

## 6. i18n (6 files)

Keys to add (tr-TR / en-US / de-DE + backend tr/en/de):

```
transferRequest.title
transferRequest.createTitle
transferRequest.descriptionPlaceholder
transferRequest.targetStore
transferRequest.status.pending
transferRequest.status.approved
transferRequest.status.rejected
transferRequest.approveConfirm
transferRequest.rejectConfirm
transferRequest.reviewNote
transferRequest.moveSuccess  (replaces old productList.moveSuccess — keep both)
notification.transferCreated
notification.transferApproved
notification.transferRejected
```

---

## 7. Verification

1. **Role gating:** Login as `StoreStaff` → Move button not visible; login as `StockOfficer` → visible
2. **Current store excluded:** Open move dialog → own store not in dropdown
3. **Pending state:** Submit transfer → products NOT moved immediately; status shows Pending in `/transfers`
4. **Approve flow:** TenantAdmin approves → products move to target store; requester gets notification
5. **Reject flow:** TenantAdmin rejects → products stay; requester gets notification
6. **SSE live test:** Keep two browser tabs open (requester + approver), create request → approver tab bell updates in real-time
7. **Offline notification:** Disconnect approver, create request, reconnect → unread badge shows on bell
8. **StockOfficer scope:** StockOfficer A (Store 1) cannot approve transfer targeted at Store 2
9. **History filters:** Filter by date range, source/target store, status → correct results
10. **Build:** `dotnet build` + `ng build` with zero errors/warnings
