# Transfer Request System

**Last Updated**: June 24, 2026

Inter-store product transfer workflow with a pending → approve/reject/cancel lifecycle, real-time SSE notifications, and full audit trail.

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
- **A sold piece does not move**: the store it was sold from is sealed with its sale. A request that names a sold product is refused, and so is the approval of a request holding a piece sold while it waited — nothing moves, reject it and ask again. Both answer `TransferRequest.Conflict.ProductsSold` (409), naming the codes. The product form and the legacy bulk move refuse the same piece with `Product.SaleCustody.SealedStore`.

> **Not the kasa transfer.** Valuables moving between kasas are a separate flow (`VaultTransfer`) — see `pos/VAULT-CASH-SYSTEM.md` → *Moving value between drawers*. The two screens share their words and their colours on purpose (Talep Eden, İnceleyen, Beklemede, a refused or cancelled request in red), so a status must wear one colour on both: `STATUS_SEVERITY` here (`features/transfers/transfer-status.ts`) and `transferSeverity` there are one table kept in two files, and the kasa side's `transfer-status.spec.ts` reads this one's table for every status, so a colour changed here fails it until the other follows.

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

| Field               | Type       | Description                                            |
| ------------------- | ---------- | ------------------------------------------------------ |
| `TransferRequestId` | `int`      | FK → `TransferRequest`                                 |
| `ProductId`         | `int`      | FK → `Product`                                         |
| `ProductCode`       | `string`   | Denormalized snapshot of `Product.Code` at request time |
| `GrossWeight`       | `decimal?` | Snapshot of `Product.GrossWeight` (grams) at request time; `null` for FixedCost products |
| `NetWeight`         | `decimal?` | Snapshot of `Product.NetWeight` (grams) at request time; `null` for FixedCost products |

**Why snapshot the weights?** Like `ProductCode`, the weights are frozen onto the item at creation time so the transfer remains a faithful historical record — its totals and per-item weights stay correct even if the product is later edited (weight corrected) or soft-deleted. List/detail/export all read these columns directly, with no join back to `Product`.

### TransferRequestStatus Enum

| Value      | Description                                                       |
| ---------- | ----------------------------------------------------------------- |
| `Pending`   | Created; awaiting review by target store admin/officer            |
| `Approved`  | Accepted; products `StoreId` updated to `TargetStoreId`           |
| `Rejected`  | Declined by a reviewer; no products moved; requester notified via SSE |
| `Cancelled` | Withdrawn by the **original requester**; no products moved        |

### EF Configuration

`TransferRequestConfiguration` (`Infrastructure/Data/Configurations/`):
- `Description` / `ReviewNote`: `HasMaxLength(500)` / `HasMaxLength(500)`
- Indexes: `(TenantId, Status)`, `(TenantId, SourceStoreId)`, `(TenantId, TargetStoreId)`
- `HasMany(Items)` with `OnDelete(Cascade)`

`TransferRequestItemConfiguration`:
- `ProductCode`: `HasMaxLength(50)`
- `GrossWeight` / `NetWeight`: `HasPrecision(9, 2)` (matches `Product` weight precision)
- Index: `TransferRequestId`

---

## Authorization Model

| Operation             | TenantAdmin                          | StockOfficer                         | StoreStaff |
| --------------------- | ------------------------------------ | ------------------------------------ | ----------- |
| Create request        | ✓ (any store)                        | ✓ (own store only as source)         | ✗           |
| View list             | ✓ (all requests)                     | ✓ (requests involving own store)     | ✗           |
| View detail           | ✓                                    | ✓ (must be source or target store)   | ✗           |
| Approve / Reject      | ✓ (incl. own request)                | ✓ (only if target store = own store, and not own request) | ✗ |
| Cancel                | ✓ (only own request)                 | ✓ (only own request)                 | ✗           |

Backend policy: `CanManageStorePolicy` (TenantAdmin or StockOfficer) on all endpoints. Business-layer guards enforce store-scoping for StockOfficers.

**Review-vs-cancel rule:** A reviewer cannot approve/reject their **own** request — except a TenantAdmin, who may review any request including ones they created. **Cancel is requester-only for every role**: nobody (not even a TenantAdmin) can cancel someone else's request; to stop another user's request a reviewer rejects it instead.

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

### Cancel path

A fourth transition, `POST /{id}/cancel`, withdraws a still-`Pending` request. It is **requester-only** (guarded by `transferRequest.IsRequestedBy(currentUser.UserId)`) — no role can cancel another user's request — sets `Status = Cancelled`, moves no products, and creates no notification. The approve/reject self-action skip plus this rule mean a TenantAdmin acting on their *own* request reviews it (approve/reject) or cancels it without ever notifying themselves.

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

| Field             | Type               | Description                                        |
| ----------------- | ------------------ | -------------------------------------------------- |
| `TenantId`        | `int`              | Tenant isolation                                   |
| `RecipientUserId` | `int`              | Recipient                                          |
| `ReferenceId`     | `int`              | The related `TransferRequest.Id` (used for deep-linking) |
| `Type`            | `NotificationType` | Event category                                     |
| `Payload`         | `string`           | The payload's own members as JSON; `Type` says which shape |
| `IsRead`          | `bool`             | Read state                                         |
| `ReadAt`          | `DateTimeOffset?`  | When marked read                                   |

### Notification Types & Payloads

The transfer request id lives in `Notification.ReferenceId` (not the payload). The payload carries **human-readable names** so the bell can render a rich line (`Source → Target · N ürün · Actor`) without extra lookups. `actorName` = the requester (Created) or the reviewer (Approved/Rejected).

| Type                       | Sent to                                                                                  | Payload fields                                                                                       |
| -------------------------- | ---------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------- |
| `TransferRequestCreated`   | TenantAdmin(s) + target StockOfficer(s) (requester excluded)                             | `{ sourceStoreId, targetStoreId, productCount, sourceStoreName, targetStoreName, actorName }`         |
| `TransferRequestApproved`  | Original requester + TenantAdmin(s) + target StockOfficer(s) (reviewer & requester excluded from observer set) | `{ sourceStoreId, targetStoreId, productCount, sourceStoreName, targetStoreName, actorName }` |
| `TransferRequestRejected`  | Original requester + TenantAdmin(s) + target StockOfficer(s) (reviewer & requester excluded from observer set) | `{ sourceStoreId, targetStoreId, productCount, sourceStoreName, targetStoreName, actorName }` |

**Self-action skip:** Approve/Reject do **not** create a notification when the reviewer is the requester (a TenantAdmin acting on their own request) — pinging yourself about your own action is noise. Similarly, **Create** excludes the requester from the recipient list.

**Observer notifications (Approved/Rejected):** When a request is approved or rejected, TenantAdmins and target-store StockOfficers (the same audience that received `TransferRequestCreated`) also receive the resolution notification. This is essential for badge accuracy — `TransferAlertsStore` refreshes only when an SSE event arrives; without the observer notification, the badge would never decrease for TenantAdmins who didn't perform the review themselves. The observer set excludes the reviewer (already knows) and the requester (gets their own notification row).

### SSE Delivery

Notifications are both **persisted** (DB) and **pushed** (SSE) simultaneously:

1. `Notification` row inserted → `SaveChangesAsync` (gives us a real `Id`)
2. `INotificationEventBus.Publish(userId, new NotificationSseEvent(notification.Id, type, referenceId, payload))`

If the user is not connected when the push happens, the event is silently dropped — the persisted row ensures the user sees it on their next `GET /api/Notifications` call (or the `initial-state` SSE event on reconnect).

### INotificationEventBus

`ConcurrentDictionary<int, Channel<NotificationSseEvent>>` keyed by `userId`.

- `Subscribe(userId)` — `AddOrUpdate` atomically; replaces stale reconnections
- `Unsubscribe(userId, reader)` — `TryRemove` + `TryComplete` the channel
- `Publish(userId, event)` — `TryWrite`; no-op if disconnected

Lifetime: **Singleton**. Registered in `Infrastructure/DependencyInjection.cs`.

> For multi-instance scaling (sticky sessions vs. Redis Pub/Sub), see [SSE-SCALING.md](platform/SSE-SCALING.md).

### SSE Stream (`GET /api/Notifications/stream`)

- Keeps alive with a `ping` event every 30 s (`WaitToReadOrPingAsync` helper with linked `CancellationTokenSource`)
- On clean disconnect: `OperationCanceledException` with `ct.IsCancellationRequested == true` → returns `false` → loop exits; `Unsubscribe` called in `finally`
- On 30 s timeout: returns `null` → `ping` emitted → loop continues

---

## API Endpoints

All routes under `/api/TransferRequests` — policy: `CanManageStorePolicy`.

| Method | Route           | Returns                                    | Notes                                           |
| ------ | --------------- | ------------------------------------------ | ----------------------------------------------- |
| POST   | `/`             | `int` (new request ID)                     | Body: `CreateTransferRequestCommand`            |
| GET    | `/`             | `PaginatedList<TransferRequestSummaryDto>` | Query params — see filters below                |
| GET    | `/{id}`         | `TransferRequestDetailDto`                 | 403 if StockOfficer's store not involved        |
| GET    | `/{id}/export`  | `.xlsx` file (`byte[]`)                     | Excel of the transfer's products (code, name, gross/net weight); 403 if StockOfficer's store not involved |
| POST   | `/{id}/approve` | 204 No Content                             | Body: `{ reviewNote? }`; 409 if not Pending; 403 if own request (non-admin) |
| POST   | `/{id}/reject`  | 204 No Content                             | Body: `{ reviewNote? }`; 409 if not Pending; 403 if own request (non-admin) |
| POST   | `/{id}/cancel`  | 204 No Content                             | Requester-only; 403 if not the creator; 409 if not Pending |

### Notification Endpoints

All routes under `/api/Notifications` — policy: any authenticated user.

| Method | Route        | Returns                  | Notes                                       |
| ------ | ------------ | ------------------------ | ------------------------------------------- |
| GET    | `/`          | `List<NotificationDto>`  | Recent, newest first; not cached            |
| POST   | `/read-all`  | 204 No Content           | `ExecuteUpdateAsync` — bulk mark read       |
| POST   | `/{id}/read` | 204 No Content           | Mark a single notification read             |
| DELETE | `/`          | 204 No Content           | `ExecuteDeleteAsync` — hard-delete all (bell "clear all") |
| GET    | `/stream`    | SSE stream               | `text/event-stream`; `initial-state` + 30 s ping |

---

## Application Handlers

### Queries

| Handler                        | Interfaces                | TTL | Notes                                                                                                       |
| ------------------------------ | ------------------------- | --- | ----------------------------------------------------------------------------------------------------------- |
| `GetTransferRequestsQuery`     | `IQuery`, `ITenantScoped` | —   | Not cached — high filter cardinality (status, stores, dates, user arrays, pagination) makes hit rate near zero; real-time operational data. StockOfficer auto-scoped to own store. |
| `GetTransferRequestDetailQuery`| `IQuery`, `ITenantScoped` | —   | Not cached; loads `Items` (incl. snapshot `GrossWeight`); item preview image uses the **Large** variant; batch-fetches store/user/product names |
| `GetTransferRequestExportQuery`| `IQuery`, `ITenantScoped` | —   | Returns `byte[]` `.xlsx` of the transfer's items via `IExportBuilder` (ClosedXML); reads snapshot weights; same StockOfficer store-scoping as detail |
| `GetNotificationsQuery`        | `IQuery`, `ITenantScoped` | —   | `WHERE RecipientUserId = currentUser.UserId ORDER BY Created DESC` (recent) |

### Commands

| Handler                        | Interfaces                                        | Invalidates    | Notes                                             |
| ------------------------------ | ------------------------------------------------- | -------------- | ------------------------------------------------- |
| `CreateTransferRequestCommand` | `ICommand<int>`, `ITenantScoped`                  | —              | 2× `SaveChangesAsync` (payload needs real `Id`); enriches payload with store/actor names; **snapshots each product's gross/net weight onto the item**; refuses a sold product |
| `ReviewTransferRequestCommand` | `ICommand`, `ITenantScoped`, `ICacheInvalidating` | `TenantReport` | One command for both decisions. Approve updates `Product.StoreId` for each item, and is refused whole while one of them is sold; reject moves nothing. Either way notifies requester + TenantAdmins + target StockOfficers (reviewer excluded); skips requester notification if reviewer == requester |
| `CancelTransferRequestCommand` | `ICommand`, `ITenantScoped`, `ICacheInvalidating` | `TenantReport` | Requester-only guard (`IsRequestedBy`); no product mutation; no notification |
| `MarkNotificationsReadCommand` | `ICommand`                                        | —              | `ExecuteUpdateAsync` bulk; not cache-invalidating |
| `MarkNotificationReadCommand`  | `ICommand`                                        | —              | Single notification mark-read (bell row open)     |
| `DeleteNotificationsCommand`   | `ICommand`                                        | —              | `ExecuteDeleteAsync` — hard-delete all for the user (bell "clear all") |

---

## DTOs

### TransferRequestSummaryDto (list view)

```
Id, Status, SourceStoreName, TargetStoreName, ItemsCount, TotalGrossWeight,
RequestedByUserId?, RequestedByFullName, RequestedByIsDeleted,
Created, ReviewedByUserId?, ReviewedByFullName?, ReviewedByIsDeleted
```

`TotalGrossWeight` (grams) is a correlated `SUM` over the items' snapshot `GrossWeight` — no join to `Product`. Store names come from the Mapster projection.

**User names do not.** They used to be concatenated in `TransferRequestMappingConfig` off the `CreatedByUser` / `ReviewedByUser` navigations — which carry the soft-delete query filter, so the column went blank the moment either account was deleted. The projection now emits only the IDs (`RequestedByUserId` maps from the audit `CreatedBy`), and `GetTransferRequestsQuery` resolves both names for the current page afterwards via `UserNameExtensions.ResolveAsync`. A deleted requester or reviewer keeps their name and arrives flagged, which the UI marks with a trash icon. Losing the two JOINs also trims the paginated list's SQL.

> Why not simply lift the filter: `IgnoreQueryFilters` is query-level, and `TransferRequest` is itself soft-deletable — see [EF-GLOBAL-QUERY-FILTER-WARNING.md](platform/EF-GLOBAL-QUERY-FILTER-WARNING.md#related-edge-case--ignorequeryfilters-is-query-level-not-per-subquery).

### TransferRequestDetailDto (detail view)

```
Id, Status, SourceStoreId, SourceStoreName, TargetStoreId, TargetStoreName,
ItemsCount, Description?, RequestedByFullName, RequestedByUserId, RequestedByIsDeleted,
Created, ReviewedAt?, ReviewedByUserId?, ReviewedByFullName?, ReviewedByIsDeleted,
ReviewNote?, Items: IReadOnlyList<TransferRequestItemDto>
```

Names are resolved the same way, and deliberately **after** the `StockOfficer` ownership check — a caller who may not see the transfer should not cost a second round trip.

### TransferRequestItemDto

```
ProductId, ProductCode, ProductName?, GrossWeight?, ThumbnailUrl?, PreviewUrl?
```

`ProductName` is fetched from the current product state (may differ from request time; `ProductCode` and `GrossWeight` are snapshotted on the item). `ThumbnailUrl` = **Small** image variant (row icon); `PreviewUrl` = **Large** variant (click-to-zoom overlay).

### NotificationDto

```
Id, Type (NotificationType), ReferenceId, Payload (NotificationPayload), IsRead, Created
```

`Payload` is typed on the wire: a closed set of shapes (`NotificationPayload`), each named by `kind`. The bell switches on `payload.kind` — nothing is parsed in the browser — and uses `ReferenceId` to deep-link to the transfer's detail dialog.

---

## Frontend

### Files

| File                                                      | Purpose                                             |
| --------------------------------------------------------- | --------------------------------------------------- |
| `features/transfers/transfer-list/transfer-list.ts`       | Main page — paginated table (incl. **Total Gross Weight** column), filter form, opens dialog; opens detail from `?detail=<id>` deep-link |
| `features/transfers/transfer-detail-dialog/transfer-detail-dialog.ts` | Detail view + approve / reject / cancel actions (`canReview` / `canCancel`); shows total item count + total gross weight + per-item gross weight; **Excel export** button (raw `HttpClient` blob → `FileDownloadHelper`); item preview opens the Large image variant |
| `features/transfers/routes.ts`                            | `TRANSFER_ROUTES` — lazy-loaded under `/transfers`  |
| `features/transfers/transfer-role.guard.ts`               | Functional guard — redirects to `/` if not `canManageStore()` |
| `core/layout/notification-bell/notification-bell.ts`| Bell — event feed (created/approved/rejected), unread **dot**, mark-all-read, clear-all, row→detail-modal. Appears in the topbar (normal mode) and in the sidebar footer (compact/topbar-hidden mode). |
| `core/services/notification-manager.ts`                   | SSE `EventSource` client (singleton); `notifications`/`unreadCount` signals; `markAllRead` / `markOneRead` / `clearAll` |
| `core/state/transfer-alerts.store.ts`                     | Derives the **sidebar "Transfers" badge** = count of Pending requests awaiting the user; refreshed on SSE + own actions |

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

### Two complementary channels

Transfer signals are split across two surfaces, each carrying the concept it is best at:

- **Sidebar "Ürün Transferleri" menu badge** = an **action counter** (number of Pending requests awaiting *my* review). Driven by `TransferAlertsStore.pendingCount`, mapped onto the row by `AppShell.menuBadges` (keyed on `routerLink`) and rendered by `SidebarNav`. It only drops when a request is actually approved/rejected (by anyone) — never on merely glancing at a list — and never needs manual clearing. On the collapsed 3rem desktop rail PrimeNG hides `.p-sidebar-menu-badge` outright, so the count degrades to a **dot** on the row's icon, with the number itself kept in the row's screen-reader text.
- **Notification bell** = the **event feed** (what happened: created/approved/rejected). Carries the durable record for the requester and — since the observer-notification fix — also updates TenantAdmins and target StockOfficers. Its overlay badge is a **dot** (unread exists) — the meaningful number lives on the menu, so the two never compete. The bell appears in the topbar under normal layout and in the sidebar footer when the topbar is hidden (compact/desktop-only mode).

### Notification Bell

- Reads from the singleton `NotificationManager` (`notifications`, `unreadCount`).
- **Placement:** rendered in the topbar under normal layout; moved to the sidebar footer (expanded state, desktop-only) when the topbar is hidden (`topbarHidden()` compact mode).
- Bell icon shows an unread **dot** (no number); click opens a PrimeNG `Popover`.
- Each row renders: type title + `Source → Target · N ürün` + actor (`👤`) + timestamp, read from the notification's typed payload.
- **Clicking a row** marks it read and navigates to `/transfers?detail=<referenceId>`; `TransferList` reads the query param and opens that request's detail dialog (works from any page, then strips the param).
- **A kasa transfer's three events (`VaultTransfer*`) are a kind of their own** in `notification-bell.ts`: the same number names a *different record* on `/transfers`, so their row draws the two kasa names from the payload and a tap opens `/my-vault/transfers?detail=<referenceId>` — the kasa list's own dialog, reached the same way.
- Header actions: ✓ "mark all read" (`POST /read-all`, clears the dot) and 🗑 "clear all" (`DELETE /api/Notifications`, empties the feed).

### NotificationManager (Angular)

- `EventSource('/api/Notifications/stream', { withCredentials: true })`, opened on auth, exponential-backoff reconnect (5 s → max 30 s).
- `initial-state` event seeds the list; live `notification` events prepend (deduped by id).
- `markAllRead()` / `markOneRead(id)` / `clearAll()` call the matching endpoints and update local signals optimistically.

### TransferAlertsStore (Angular)

- `pendingCount` signal; `refreshProducts()` re-reads `getTransferRequests(status=Pending, …).totalCount` (StockOfficer scoped to `targetStoreId = own store`; TenantAdmin sees all).
- Recounts on a live transfer-request notification (covers cross-reviewer activity), when the notification stream reconnects, on login, and after the user's own approve/reject/create (`transfer-list` calls `refreshProducts()`).
- `vaultPendingCount` is the same counter for kasa transfers (`getTransfers({ AwaitingMyReview: true })`, which the server answers with the review's own rule), for every tenant role rather than `canManageStore`. **Each count re-asks only for its own kind of event** (`refreshVaults()` is the kasa one's): a product approval cannot move the kasa count, nor the other way round. It lands on the "Kasa Transferleri" row, which is a *child* of "Kasa": `SidebarNav` renders a child's count, and puts a dot on the group's row while the group is shut or the rail is collapsed — both hide the child.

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
| `ReviewTransferRequestCommand` | `TenantReport`   |
| `CancelTransferRequestCommand` | `TenantReport`   |

`TenantReport` is invalidated on approve (product `StoreId` changes affect store distribution counts in the tenant report) and, for consistency, on reject/cancel as the request leaves the Pending set.

`CreateTransferRequestCommand` does not invalidate any cache — it no longer participates in the caching pipeline.
