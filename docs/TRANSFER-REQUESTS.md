# Transfer Request System

**Last Updated**: June 4, 2026

Inter-store product transfer workflow with a pending → approve/reject lifecycle, real-time SSE notifications, and full audit trail.

---

## Table of Contents

1. [Overview](#overview)
2. [Domain](#domain)
3. [Authorization Model](#authorization-model)
4. [Approval Workflow](#approval-workflow)
5. [Notification Model](#notification-model)
6. [API Endpoints](#api-endpoints)
7. [Application Handlers](#application-handlers)
8. [DTOs](#dtos)
9. [Frontend](#frontend)
10. [Cache Strategy](#cache-strategy)

---

## Overview

A **TransferRequest** moves one or more products from a source store to a target store within the same tenant. The transfer is not immediate — it creates a `Pending` request that must be approved by a TenantAdmin or the target store's StockOfficer before any products change hands.

Key design decisions:
- **No immediate move**: Creates a request; products stay in the source store until approval.
- **Real-time feedback**: SSE pushes notifications to recipients on create, and to the requester on approve/reject.
- **StockOfficer scoping**: StockOfficers can only see and act on transfers involving their assigned store.
- **Source store validation**: All products in a single request must come from the same source store.

---

## Domain

### TransferRequest

Extends `FullAuditableEntity<int>`, implements `ITenantEntity` (soft-delete + tenant filter apply automatically).

| Field               | Type                    | Description                                          |
| ------------------- | ----------------------- | ---------------------------------------------------- |
| `TenantId`          | `int`                   | Tenant isolation                                     |
| `SourceStoreId`     | `int`                   | FK — store products are moving from                  |
| `TargetStoreId`     | `int`                   | FK — store products are moving to                    |
| `RequestedByUserId` | `int`                   | FK — user who created the request                    |
| `Status`            | `TransferRequestStatus` | Current state (default: `Pending`)                   |
| `Description`       | `string?`               | Optional requester note                              |
| `ReviewedByUserId`  | `int?`                  | FK — user who approved or rejected                   |
| `ReviewNote`        | `string?`               | Optional reviewer note                               |
| `ReviewedAt`        | `DateTimeOffset?`       | Timestamp of approval/rejection                      |

**Navigation**: `Items` (`ICollection<TransferRequestItem>`) — cascade delete on parent delete.

### TransferRequestItem

Extends `BaseEntity<int>` (no soft delete, no audit).

| Field               | Type     | Description                                            |
| ------------------- | -------- | ------------------------------------------------------ |
| `TransferRequestId` | `int`    | FK → `TransferRequest`                                 |
| `ProductId`         | `int`    | FK → `Product`                                         |
| `ProductCode`       | `string` | Denormalized snapshot of `Product.Code` at request time |

### TransferRequestStatus Enum

| Value      | Description                                                       |
| ---------- | ----------------------------------------------------------------- |
| `Pending`  | Created; awaiting review by target store admin/officer            |
| `Approved` | Accepted; products `StoreId` updated to `TargetStoreId`           |
| `Rejected` | Declined; no products moved; requester notified via SSE           |

### EF Configuration

`TransferRequestConfiguration` (`Infrastructure/Data/Configurations/`):
- `Description` / `ReviewNote`: `HasMaxLength(500)` / `HasMaxLength(500)`
- Indexes: `(TenantId, Status)`, `(TenantId, SourceStoreId)`, `(TenantId, TargetStoreId)`
- `HasMany(Items)` with `OnDelete(Cascade)`

`TransferRequestItemConfiguration`:
- `ProductCode`: `HasMaxLength(50)`
- Index: `TransferRequestId`

---

## Authorization Model

| Operation             | TenantAdmin               | StockOfficer                         | StoreStaff |
| --------------------- | ------------------------- | ------------------------------------ | ----------- |
| Create request        | ✓ (any store)             | ✓ (own store only as source)         | ✗           |
| View list             | ✓ (all requests)          | ✓ (requests involving own store)     | ✗           |
| View detail           | ✓                         | ✓ (must be source or target store)   | ✗           |
| Approve / Reject      | ✓                         | ✓ (only if target store = own store) | ✗           |

Backend policy: `TenantAdminOrStockOfficerPolicy` on all endpoints. Business-layer guards enforce store-scoping for StockOfficers.

---

## Approval Workflow

```
Requester (TenantAdmin or StockOfficer)
  │
  │  POST /api/TransferRequests
  │  ┌──────────────────────────────────────────────────────────────┐
  │  │ 1. Validate: target store exists                             │
  │  │ 2. Validate: all products exist and are not deleted          │
  │  │ 3. Validate: all products share same source store            │
  │  │ 4. StockOfficer: source must == own store                    │
  │  │ 5. Validate: source ≠ target                                 │
  │  │ 6. Create TransferRequest + Items (Status = Pending)         │
  │  │ 7. Create Notification rows for: TenantAdmin(s) of tenant    │
  │  │    + StockOfficers assigned to target store                  │
  │  │ 8. Save; push SSE to each recipient                          │
  │  └──────────────────────────────────────────────────────────────┘
  │
  ▼
Reviewers receive bell notification in real time

  ┌─────────────────────────────┐
  │ POST /{id}/approve          │
  │ POST /{id}/reject           │
  │                             │
  │ Guards:                     │
  │ • Status must be Pending    │
  │ • StockOfficer: target store│
  │   must == own store         │
  └─────────────────────────────┘
       │                  │
   Approve              Reject
       │                  │
       ▼                  ▼
  Product.StoreId    Status = Rejected
  = TargetStoreId    (no product move)
  Status = Approved
       │                  │
       └─────────┬────────┘
                 ▼
      SSE notification → Requester
      (TransferRequestApproved / Rejected)
```

### Source Store Determination

- **StockOfficer**: `sourceStoreId = currentUser.StoreId` (enforced; all products must belong to it)
- **TenantAdmin**: Derived from the product set — all products must share the same `StoreId` (mixed-store request → `MixedSourceStores` error)

### Recipient Discovery

`CreateTransferRequestCommand` queries ASP.NET Core Identity tables directly (not through EF global filters, which don't apply to Identity):

- `GetUserIdsByRoleAndTenantAsync(Roles.TenantAdmin, tenantId)` — all TenantAdmins in the tenant
- `GetUserIdsByRoleAndStoreAsync(Roles.StockOfficer, targetStoreId)` — StockOfficers whose `store_id` claim matches

This avoids cross-tenant leakage because both lookups are scoped by tenant or store.

---

## Notification Model

### Notification Entity

Extends `BaseAuditableEntity<int>`, implements `ITenantEntity`.

| Field      | Type               | Description                                        |
| ---------- | ------------------ | -------------------------------------------------- |
| `TenantId` | `int`              | Tenant isolation                                   |
| `UserId`   | `int`              | Recipient                                          |
| `Type`     | `NotificationType` | Event category                                     |
| `Payload`  | `string`           | JSON payload (varies by type — see below)          |
| `IsRead`   | `bool`             | Read state                                         |
| `ReadAt`   | `DateTimeOffset?`  | When marked read                                   |

### Notification Types & Payloads

| Type                       | Sent to                      | Payload fields                                                          |
| -------------------------- | ---------------------------- | ----------------------------------------------------------------------- |
| `TransferRequestCreated`   | TenantAdmin(s) + target StockOfficer(s) | `{ transferRequestId, sourceStoreId, targetStoreId, productCount }` |
| `TransferRequestApproved`  | Original requester           | `{ transferRequestId, targetStoreId, productCount }`                    |
| `TransferRequestRejected`  | Original requester           | `{ transferRequestId, targetStoreId }`                                  |

### SSE Delivery

Notifications are both **persisted** (DB) and **pushed** (SSE) simultaneously:

1. `Notification` row inserted → `SaveChangesAsync` (gives us a real `Id`)
2. `INotificationService.Push(userId, new NotificationSseEvent(notification.Id, type, payload))`

If the user is not connected when the push happens, the event is silently dropped — the persisted row ensures the user sees it on their next `GET /api/Notifications` call.

### INotificationService

`ConcurrentDictionary<int, Channel<NotificationSseEvent>>` keyed by `userId`.

- `Subscribe(userId)` — `AddOrUpdate` atomically; replaces stale reconnections
- `Unsubscribe(userId)` — `TryRemove` + `TryComplete` the channel
- `Push(userId, event)` — `TryWrite`; no-op if disconnected

Lifetime: **Singleton**. Registered in `Infrastructure/DependencyInjection.cs`.

> For multi-instance scaling (sticky sessions vs. Redis Pub/Sub), see [SSE-SCALING.md](SSE-SCALING.md).

### SSE Stream (`GET /api/Notifications/stream`)

- Keeps alive with a `ping` event every 30 s (`WaitToReadOrPingAsync` helper with linked `CancellationTokenSource`)
- On clean disconnect: `OperationCanceledException` with `ct.IsCancellationRequested == true` → returns `false` → loop exits; `Unsubscribe` called in `finally`
- On 30 s timeout: returns `null` → `ping` emitted → loop continues

---

## API Endpoints

All routes under `/api/TransferRequests` — policy: `TenantAdminOrStockOfficerPolicy`.

| Method | Route           | Returns                                    | Notes                                           |
| ------ | --------------- | ------------------------------------------ | ----------------------------------------------- |
| POST   | `/`             | `int` (new request ID)                     | Body: `CreateTransferRequestCommand`            |
| GET    | `/`             | `PaginatedList<TransferRequestSummaryDto>` | Query params — see filters below                |
| GET    | `/{id}`         | `TransferRequestDetailDto`                 | 403 if StockOfficer's store not involved        |
| POST   | `/{id}/approve` | 204 No Content                             | Body: `{ reviewNote? }`; 409 if not Pending     |
| POST   | `/{id}/reject`  | 204 No Content                             | Body: `{ reviewNote? }`; 409 if not Pending     |

### Notification Endpoints

All routes under `/api/Notifications` — policy: any authenticated user.

| Method | Route      | Returns                  | Notes                               |
| ------ | ---------- | ------------------------ | ----------------------------------- |
| GET    | `/`        | `List<NotificationDto>`  | Last 50, newest first; not cached   |
| POST   | `/read-all`| 204 No Content           | `ExecuteUpdateAsync` — bulk update  |
| GET    | `/stream`  | SSE stream               | `text/event-stream`; 30 s ping      |

---

## Application Handlers

### Queries

| Handler                        | Interfaces                | TTL | Notes                                                                                                       |
| ------------------------------ | ------------------------- | --- | ----------------------------------------------------------------------------------------------------------- |
| `GetTransferRequestsQuery`     | `IQuery`, `ITenantScoped` | —   | Not cached — high filter cardinality (status, stores, dates, user arrays, pagination) makes hit rate near zero; real-time operational data. StockOfficer auto-scoped to own store. |
| `GetTransferRequestDetailQuery`| `IQuery`, `ITenantScoped` | —   | Not cached; loads `Items`; batch-fetches store/user/product names |
| `GetNotificationsQuery`        | `IQuery`, `ITenantScoped` | —   | `WHERE UserId = currentUser.UserId ORDER BY Created DESC TAKE 50` |

### Commands

| Handler                        | Interfaces                                        | Invalidates    | Notes                                             |
| ------------------------------ | ------------------------------------------------- | -------------- | ------------------------------------------------- |
| `CreateTransferRequestCommand` | `ICommand<int>`, `ITenantScoped`                  | —              | 2× `SaveChangesAsync` (payload needs real `Id`)   |
| `ApproveTransferRequestCommand`| `ICommand`, `ITenantScoped`, `ICacheInvalidating` | `TenantReport` | Updates `Product.StoreId` for each item           |
| `RejectTransferRequestCommand` | `ICommand`, `ITenantScoped`, `ICacheInvalidating` | `TenantReport` | No product mutation                               |
| `MarkNotificationsReadCommand` | `ICommand`, `ITenantScoped`                       | —              | `ExecuteUpdateAsync` bulk; not cache-invalidating |

---

## DTOs

### TransferRequestSummaryDto (list view)

```
Id, Status, SourceStoreId, SourceStoreName, TargetStoreId, TargetStoreName,
ProductCount, Description, RequestedByFullName, Created,
ReviewedAt?, ReviewedByFullName?, ReviewNote?
```

Store names and user full names are batch-fetched for the current page only (no N+1).

### TransferRequestDetailDto (detail view)

All summary fields plus:

```
Items: IReadOnlyList<TransferRequestItemDto>
```

### TransferRequestItemDto

```
ProductId, ProductCode, ProductName?
```

`ProductName` is fetched from the current product state (may differ from the state at request time, but code is snapshotted in `TransferRequestItem.ProductCode`).

### NotificationDto

```
Id, Type (NotificationType), Payload (JSON string), IsRead, Created
```

The frontend parses `Payload` per `Type` to render notification text.

---

## Frontend

### Files

| File                                                      | Purpose                                             |
| --------------------------------------------------------- | --------------------------------------------------- |
| `features/transfers/transfer-list/transfer-list.ts`       | Main page — paginated table, filter form, opens dialog |
| `features/transfers/transfer-detail-dialog/transfer-detail-dialog.ts` | Detail view + approve/reject actions       |
| `features/transfers/routes.ts`                            | `TRANSFER_ROUTES` — lazy-loaded under `/transfers`  |
| `features/transfers/transfer-role.guard.ts`               | Functional guard — redirects to `/` if not `canManageStore()` |
| `shared/components/notification-bell/notification-bell.ts`| Bell icon with unread badge; PrimeNG `Popover`      |
| `core/services/notification.service.ts`                   | SSE `EventSource` client; exponential backoff reconnect |

### Route

```
/transfers  → TransferList [transferRoleGuard — TenantAdmin or StockOfficer]
```

Lazy-loaded in `app.routes.ts`:

```typescript
{
  path: 'transfers',
  loadChildren: () => import('./features/transfers/routes').then(m => m.TRANSFER_ROUTES)
}
```

### Role Guard

`transferRoleGuard` uses `SessionStore.canManageStore()` (computed: `isTenantAdmin() || isStockOfficer()`). Redirects to `/` on fail.

### Notification Bell

- SSE connection opened on `ngOnInit` via `NotificationService`
- Bell shows unread count badge; click opens PrimeNG `Popover`
- "Mark all read" calls `POST /api/Notifications/read-all`
- List items link to `/transfers` filtered by the `transferRequestId` in payload

### NotificationService (Angular)

- `EventSource('/api/Notifications/stream', { withCredentials: true })`
- Reconnect with exponential backoff (initial 5 s → max 30 s) on `onerror`
- `loadNotifications()` — `GET /api/Notifications` via NSwag client
- `markAllRead()` — `POST /api/Notifications/read-all`, then clears local unread count

### Product Move Dialog (modified)

`ProductMoveDialog` now calls `TransferRequestsClient.createTransferRequest()` instead of the legacy `BulkMoveProductsToStoreCommand`. The dialog:
- Excludes the product's current store from the target dropdown
- Adds an optional `Description` field
- Shows the "Move" button only when `sessionStore.canManageStore()`

---

## Cache Strategy

Transfer request queries are **not cached**. The list query has very high filter cardinality (status × stores × date ranges × user ID arrays × pagination), so the cache hit rate is near zero. Transfer requests are also operationally real-time — approvals and rejections happen frequently and users expect immediate feedback after any state change.

Commands that still invalidate the cache:

| Command                        | Tags invalidated |
| ------------------------------ | ---------------- |
| `ApproveTransferRequestCommand`| `TenantReport`   |
| `RejectTransferRequestCommand` | `TenantReport`   |

`TenantReport` is invalidated on approve/reject because product `StoreId` changes affect the store distribution counts in the tenant report.

`CreateTransferRequestCommand` does not invalidate any cache — it no longer participates in the caching pipeline.
