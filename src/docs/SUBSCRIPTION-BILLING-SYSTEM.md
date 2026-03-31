# Subscription & Billing System

Production-ready multi-tenant subscription system with fair billing, plan-based feature gating, grace periods, and tiered access control.

---

## Table of Contents

- [Design Principles](#design-principles)
- [Architecture Overview](#architecture-overview)
- [Domain Model](#domain-model)
  - [Entity Hierarchy](#entity-hierarchy)
  - [Enums](#enums)
  - [Status Computation](#status-computation)
  - [Domain Errors](#domain-errors)
- [Fair Billing](#fair-billing)
  - [Rules](#fair-billing-rules)
  - [Multiplier Support](#multiplier-support)
  - [Supplementary Payments](#supplementary-payments)
- [Feature Gating & Plan Limits](#feature-gating--plan-limits)
- [Access Control & Middleware](#access-control--middleware)
  - [Access Levels by Status](#access-levels-by-status)
  - [Status Lifecycle Timeline](#status-lifecycle-timeline)
  - [Middleware Flow](#middleware-flow)
  - [Response Headers](#response-headers)
- [Caching Strategy](#caching-strategy)
- [API Endpoints](#api-endpoints)
- [Frontend Integration](#frontend-integration)
  - [Subscription Store](#subscription-store)
  - [HTTP Interceptor](#http-interceptor)
  - [UI Components](#ui-components)
- [Configuration Reference](#configuration-reference)
- [Query Patterns](#query-patterns)
- [Scenarios & Edge Cases](#scenarios--edge-cases)
- [Future Considerations](#future-considerations)

---

## Design Principles

| Principle                     | Description                                                                 |
| ----------------------------- | --------------------------------------------------------------------------- |
| **Status = Computed**         | Status is never stored — always calculated from period dates and payments.  |
| **Single Subscription**       | Each tenant has exactly one `Subscription` for its entire lifetime.         |
| **Soft Lock Over Hard Lock**  | Users are never fully blocked — payment page is always accessible.          |
| **Fair Billing**              | Customers are never charged for service they couldn't use.                  |
| **SuperAdmin = Full Control** | SuperAdmin can override any rule; all write operations are SuperAdmin-only. |
| **Audit Everything**          | All entities inherit auditable fields and soft-delete where applicable.     |

---

## Architecture Overview

```
Tenant (1:1) ─→ Subscription (1:N) ─→ SubscriptionPeriod (1:N) ─→ Payment
```

**Single Subscription Principle:** A tenant has exactly one `Subscription` throughout its lifetime. The EF unique index on `Subscriptions(TenantId)` enforces this. Reactivation adds a new `SubscriptionPeriod` to the existing subscription — never a new row.

**Why?**

- No `EndedAt` field needed — status is always derived from periods
- Query simplicity: `WHERE TenantId = @id` (unique index, no filters)
- Pay-to-reactivate: a new payment creates a new period → status becomes Active
- Churn/reactivation dates are tracked via period history, not subscription rows

---

## Domain Model

### Entity Hierarchy

```
BaseEntity<int>              → Id
└─ BaseAuditableEntity<int>  → + Created, CreatedBy, LastModified, LastModifiedBy
   └─ Subscription           ← ITenantEntity
   └─ SubscriptionPeriod
   └─ Payment                ← ITenantEntity
```

#### Subscription

| Property             | Type                                      | Description                                                              |
| -------------------- | ----------------------------------------- | ------------------------------------------------------------------------ |
| `Id`                 | `int`                                     | Primary key                                                              |
| `TenantId`           | `int`                                     | FK to Tenant (unique index — one per tenant)                             |
| `Plan`               | `SubscriptionPlan`                        | Current plan tier (Basic / Pro / Enterprise)                             |
| `BillingCycle`       | `BillingCycle`                            | Monthly or Yearly                                                        |
| `StartedAt`          | `DateOnly`                                | Date when subscription was first activated                               |
| `CancelAtPeriodEnd`  | `bool`                                    | When `true`, skips grace/suspended windows and goes directly to Inactive |
| `CancellationReason` | `string?`                                 | Operator note (max 1000 chars)                                           |
| `Periods`            | `IReadOnlyCollection<SubscriptionPeriod>` | All billing periods                                                      |

**Key Methods:**

- `GetStatusSnapshot(suspensionBufferDays, referenceDate)` → `SubscriptionStatusSnapshot` — Single source of truth for status
- `GetCurrentPeriod(suspensionBufferDays, referenceDate)` → `SubscriptionPeriod?` — _(private)_ Period covering the reference date
- `GetLatestValidPeriod()` → `SubscriptionPeriod?` — Latest paid or trial period
- `CreatePeriodForPayment(amount, periodCount, gracePeriodDays, today)` → `SubscriptionPeriod` — Fair billing logic
- `AddPeriod(period)` — Adds a period to the backing collection

#### SubscriptionPeriod

| Property         | Type               | Description                                            |
| ---------------- | ------------------ | ------------------------------------------------------ |
| `Id`             | `int`              | Primary key                                            |
| `SubscriptionId` | `int`              | FK to parent Subscription                              |
| `PeriodStart`    | `DateOnly`         | Inclusive start date                                   |
| `PeriodEnd`      | `DateOnly`         | Inclusive end date                                     |
| `GracePeriodEnd` | `DateOnly`         | Typically `PeriodEnd + 7 days` (configurable)          |
| `Amount`         | `decimal(18,2)`    | Charged amount                                         |
| `PlanSnapshot`   | `SubscriptionPlan` | Immutable — set once at period creation, never updated |
| `IsTrial`        | `bool`             | `true` = free trial (Amount=0, no payment required)    |
| `Payments`       | `List<Payment>`    | 1:N — primary payment + supplementary payments         |

#### Payment

| Property               | Type             | Description                                         |
| ---------------------- | ---------------- | --------------------------------------------------- |
| `Id`                   | `int`            | Primary key                                         |
| `TenantId`             | `int`            | FK to paying tenant                                 |
| `Amount`               | `decimal(18,2)`  | Payment amount                                      |
| `PaidAt`               | `DateTimeOffset` | When payment was received                           |
| `PaymentMethod`        | `PaymentMethod`  | Manual / BankTransfer / CreditCard                  |
| `TransactionReference` | `string?`        | Bank receipt number, gateway ID (unique per tenant) |
| `InvoiceUrl`           | `string?`        | URL to invoice PDF                                  |
| `Notes`                | `string?`        | Additional notes                                    |
| `SubscriptionPeriodId` | `int?`           | FK to billing period (nullable for legacy data)     |

#### SubscriptionStatusSnapshot

Immutable record returned by `GetStatusSnapshot()`:

```csharp
public sealed record SubscriptionStatusSnapshot(
    SubscriptionStatus Status,
    AccessLevel AccessLevel,
    int? DaysRemaining,        // null when Inactive
    bool IsTrial,
    SubscriptionPeriod? CurrentPeriod
);
```

### Enums

```csharp
public enum SubscriptionPlan
{
    Basic = 1,
    Pro = 2,
    Enterprise = 3,
}

public enum BillingCycle
{
    Monthly = 1,
    Yearly = 12,
}

// Computed — NEVER stored in database
public enum SubscriptionStatus
{
    Active,     // date ≤ PeriodEnd
    Overdue,    // PeriodEnd < date ≤ GracePeriodEnd
    Suspended,  // GracePeriodEnd < date ≤ GracePeriodEnd + SuspensionPeriodDays
    Inactive,   // beyond all windows, or no valid period
}

public enum AccessLevel
{
    Full,        // Active or Overdue
    ReadOnly,    // Suspended
    PaymentOnly, // Inactive
}

public enum PaymentMethod
{
    Manual = 0,       // SuperAdmin entry
    BankTransfer = 1, // EFT/Havale — requires TransactionReference
    CreditCard = 2,   // Manual entry (future: gateway integration)
}
```

### Status Computation

`Subscription.GetStatusSnapshot()` is the **single source of truth**. No status is ever persisted.

```
Logic Flow (sequential, first match wins):
─────────────────────────────────────────
1. No current period           → Inactive / PaymentOnly
2. Non-trial + no payments     → Inactive / PaymentOnly
3. Trial + date > PeriodEnd    → Inactive / PaymentOnly  (trials skip grace/suspension)
4. CancelAtPeriodEnd + expired → Inactive / PaymentOnly  (clean exit, skip grace/suspension)
5. date ≤ PeriodEnd            → Active  / Full
6. date ≤ GracePeriodEnd       → Overdue / Full
7. date ≤ Grace + Suspension   → Suspended / ReadOnly
8. else                        → Inactive / PaymentOnly
```

**DaysRemaining** indicates days until the _next_ status transition:

- Active → days until PeriodEnd
- Overdue → days until GracePeriodEnd
- Suspended → days until end of suspension window
- Inactive → `null`

**Current Period Resolution:**
A period is "current" if `PeriodStart ≤ date ≤ GracePeriodEnd + SuspensionPeriodDays`. When multiple periods overlap, the one with the latest `PeriodStart` wins.

### Domain Errors

Errors are defined as `static readonly` in `SubscriptionErrors` and `PaymentErrors` — never created inline.

**SubscriptionErrors:**

| Code                                                        | Type       | Description                           |
| ----------------------------------------------------------- | ---------- | ------------------------------------- |
| `Subscription.NotFound`                                     | NotFound   | Subscription not found                |
| `Subscription.Create.AlreadyExists`                         | Conflict   | Tenant already has a subscription     |
| `Subscription.Cancel.AlreadyCancelled`                      | Conflict   | Already marked for cancellation       |
| `Subscription.Update.NoChange`                              | Validation | At least one field must change        |
| `Subscription.Payment.DuplicateReference`                   | Conflict   | TransactionReference already exists   |
| `Subscription.Payment.NoPeriodToSupplement`                 | Validation | No period to attach supplementary to  |
| `Subscription.UndoCancellation.NotScheduledForCancellation` | Conflict   | Not scheduled for cancellation        |
| `Subscription.GetByTenant.Unauthorized`                     | Forbidden  | Not authorized to view                |
| `Subscription.Limit.UsersReached`                           | Forbidden  | User limit reached (parameterized)    |
| `Subscription.Limit.StoresReached`                          | Forbidden  | Store limit reached (parameterized)   |
| `Subscription.Limit.ProductsReached`                        | Forbidden  | Product limit reached (parameterized) |

**PaymentErrors:**

| Code                              | Type       | Description                      |
| --------------------------------- | ---------- | -------------------------------- |
| `Payment.Record.InvalidAmount`    | Validation | Amount must be > 0               |
| `Payment.Record.InvalidDate`      | Validation | Cannot be in the future          |
| `Payment.Record.InvalidMethod`    | Validation | Invalid payment method           |
| `Payment.Record.MissingReference` | Validation | Required for bank transfers      |
| `Payment.Record.AlreadyPaid`      | Conflict   | Period already paid              |
| `Payment.Duplicate`               | Conflict   | Duplicate payment for period     |
| `Payment.Record.AmountMismatch`   | Validation | Amount doesn't match period      |
| `Payment.NotFound`                | NotFound   | Payment not found                |
| `Payment.Tenant.NoPayments`       | NotFound   | Tenant has no payment history    |
| `Payment.Modify.AlreadyProcessed` | Validation | Cannot modify processed payment  |
| `Payment.Delete.ActivePeriod`     | Validation | Cannot delete with active period |

---

## Fair Billing

### Fair Billing Rules

The fair billing logic lives in `Subscription.CreatePeriodForPayment()`. It determines the period start date based on subscription history:

| Scenario                      | Condition                               | Period Start                   | Reason                                          |
| ----------------------------- | --------------------------------------- | ------------------------------ | ----------------------------------------------- |
| **First Payment**             | No previous paid/trial period           | TODAY                          | Service starts on payment date                  |
| **Renewal (within grace)**    | `today ≤ lastPaidPeriod.GracePeriodEnd` | `lastPaidPeriod.PeriodEnd + 1` | Continuity — customer keeps their billing cycle |
| **Reactivation (past grace)** | `today > lastPaidPeriod.GracePeriodEnd` | TODAY                          | Fresh start — old cycle ended                   |

```csharp
// Actual implementation in Subscription.CreatePeriodForPayment()
var lastPaidPeriod = GetLatestValidPeriod(); // Latest paid or trial period

if (lastPaidPeriod is null)
{
    periodStart = today;                              // No history → fresh start
}
else
{
    var daysSinceGraceEnd = today.DayNumber - lastPaidPeriod.GracePeriodEnd.DayNumber;

    if (daysSinceGraceEnd <= 0)
        periodStart = lastPaidPeriod.PeriodEnd.AddDays(1);  // Within grace → continuity
    else
        periodStart = today;                                  // Past grace → fresh start
}
```

### Multiplier Support

`PeriodCount` controls how many billing cycles a single payment covers:

- **Formula:** `PeriodEnd = PeriodStart + (BillingCycle months × PeriodCount) − 1 day`
- **Monthly plan, 3-month payment:** `PeriodEnd = Start + (1 × 3) months − 1 day`
- **Yearly plan, 2-year payment:** `PeriodEnd = Start + (12 × 2) months − 1 day`
- **Valid range:** 1–36 for standard payments

```csharp
var cycleMonths = BillingCycle == BillingCycle.Monthly ? 1 : 12;
var totalMonths = cycleMonths * periodCount;
var periodEnd = periodStart.AddMonths(totalMonths).AddDays(-1);
var gracePeriodEnd = periodEnd.AddDays(gracePeriodDays);
```

### Supplementary Payments

When `IsSupplementary = true` in `RecordPaymentCommand`:

- No new period is created
- The payment is linked to the latest existing period _(by `PeriodStart` descending — regardless of payment status)_
- Use case: upgrade price difference, partial payment, top-up
- Requires at least one existing period (returns `NoPeriodToSupplement` otherwise)
- Does **not** reset `CancelAtPeriodEnd` (only new-period payments do)

---

## Feature Gating & Plan Limits

Plan limits are enforced via `ISubscriptionLimitService`:

```csharp
public interface ISubscriptionLimitService
{
    Task<LimitCheckResult> CanAddUserAsync(int tenantId);
    Task<LimitCheckResult> CanAddProductAsync(int tenantId);
    Task<LimitCheckResult> CanAddStoreAsync(int tenantId);
    Task<bool> HasFeatureAsync(int tenantId, string feature);
    Task<UsageInfo> GetCurrentUsageAsync(int tenantId);
}
```

**Limit checking is explicit in command handlers** — not in a pipeline behavior:

```csharp
public async Task<Result<int>> Handle(CreateStoreCommand request, CancellationToken ct)
{
    var check = await limitService.CanAddStoreAsync(tenantId, ct);
    if (!check.IsAllowed)
        return Result.Failure<int>(SubscriptionErrors.StoreLimitReached(check.CurrentCount, check.Limit));
    // ... create store
}
```

**Downgrade follows the Grandfather Clause pattern:**

- Existing data is preserved (never deleted)
- Viewing and editing existing resources is always allowed
- New additions are blocked when over the new limit
- `PlanSnapshot` on existing periods is never updated — it's an immutable historical record
- Access control reads `Subscription.Plan`, not `PlanSnapshot`

---

## Access Control & Middleware

### Access Levels by Status

| Status        | Login | View Data      | Edit Data | Add New | Payment Page      |
| ------------- | ----- | -------------- | --------- | ------- | ----------------- |
| **Active**    | ✅    | ✅             | ✅        | ✅      | ✅                |
| **Overdue**   | ✅    | ✅             | ✅        | ✅      | ✅ (+ warning)    |
| **Suspended** | ✅    | ✅ (read-only) | ❌        | ❌      | ✅                |
| **Inactive**  | ✅    | ❌             | ❌        | ❌      | ✅ (payment only) |

### Status Lifecycle Timeline

```
                Grace (7 days)          Suspension (30 days)
   PeriodEnd ──────────────────────────────────────────────────→ Inactive
       │                  │                       │                  │
    Active             Overdue                Suspended          Inactive
   (Full)           (Full + banner)          (ReadOnly)       (PaymentOnly)
```

**Trial periods skip grace/suspension entirely** — once `PeriodEnd` passes, status goes directly to Inactive.

**CancelAtPeriodEnd** also skips the Overdue→Suspended cycle — once `PeriodEnd` passes, status goes directly to Inactive.

### Middleware Flow

`SubscriptionStatusMiddleware` runs for every authenticated tenant request:

```
Request
  │
  ├─ CORS preflight / favicon? → pass through (no headers, no enforcement)
  │
  ├─ Unauthenticated or no TenantId (SuperAdmin)? → pass through
  │
  ├─ Fetch status from ISubscriptionStatusService (cached)
  │
  ├─ Append X-Subscription-* headers to response
  │
  ├─ Whitelisted path? → pass through
  │
  ├─ Status fetch failed? → 503 Service Unavailable
  │
  └─ Enforce access policy:
       ├─ Full       → pass through
       ├─ ReadOnly   → allow GET/HEAD on read-only paths, block writes (403)
       └─ PaymentOnly → block all (402 Payment Required)
```

**Whitelisted paths** (always accessible regardless of status):

- `/api/subscriptions/record-payment`
- `/api/users/identity/login`, `/api/users/identity/refresh`, `/api/users/identity/logout`
- `/api/users/register`, `/api/users/profile`, `/api/users/logout`
- `/api/admin/impersonation`
- `/swagger/`

**Read-only paths** (accessible during Suspended status for GET/HEAD):

- `/api/products`, `/api/stores`, `/api/users`
- `/api/subscriptions`, `/api/tenantcategorysettings`

### Response Headers

Every authenticated tenant response includes:

| Header                  | Values                                       | Description                       |
| ----------------------- | -------------------------------------------- | --------------------------------- |
| `X-Subscription-Status` | `Active`, `Overdue`, `Suspended`, `Inactive` | Current computed status           |
| `X-Access-Level`        | `Full`, `ReadOnly`, `PaymentOnly`            | Derived access level              |
| `X-Days-Remaining`      | Integer or absent                            | Days until next status transition |
| `X-Is-Trial`            | `true` / `false`                             | Whether current period is a trial |

---

## Caching Strategy

`CachedSubscriptionStatusService` uses **HybridCache** (L1 in-process + optional L2 distributed):

- **Cache key:** `subscription:status:{tenantId}`
- **TTL:** `min(24 hours, time-until-midnight-UTC)` — ensures date-boundary transitions are picked up
- **Stampede protection:** HybridCache coalesces concurrent requests for the same key into a single DB fetch
- **Invalidation:** Event-driven via `SubscriptionStatusChangedEvent` (published on creation, payment, update, cancel, undo-cancellation)
- **Self-healing:** Midnight-boundary TTL is a safety net for date-based transitions that occur without events

```csharp
// Cache invalidation flow
RecordPaymentCommandHandler
  → dbContext.SaveChangesAsync()
  → statusChangeNotifier.NotifyChangedAsync(tenantId)
    → MediatR publishes SubscriptionStatusChangedEvent
      → InvalidateSubscriptionCache handler
        → cache.RemoveAsync("subscription:status:{tenantId}")
```

---

## API Endpoints

All endpoints are grouped under `/api/subscriptions`.

### Admin Endpoints (TenantAdmin or SuperAdmin)

| Method | Route                | Description                                    | Response                |
| ------ | -------------------- | ---------------------------------------------- | ----------------------- |
| GET    | `/tenant/{tenantId}` | Full subscription details + periods + payments | `SubscriptionDetailDto` |
| GET    | `/usage/{tenantId}`  | Current resource usage vs plan limits          | `UsageInfoDto`          |

- **SuperAdmin:** can query any tenant
- **TenantAdmin:** restricted to own tenant

### Platform Endpoints (SuperAdmin only)

| Method | Route                | Description                         | Response                |
| ------ | -------------------- | ----------------------------------- | ----------------------- |
| POST   | `/`                  | Create subscription for a tenant    | `int` (subscription ID) |
| POST   | `/record-payment`    | Record payment with fair billing    | `int` (payment ID)      |
| POST   | `/update`            | Change plan and/or billing cycle    | 204 No Content          |
| POST   | `/cancel`            | Schedule cancellation at period end | 204 No Content          |
| POST   | `/undo-cancellation` | Revert a pending cancellation       | 204 No Content          |

### Command Signatures

```csharp
// Create
public sealed record CreateSubscriptionCommand(
    int TenantId,
    SubscriptionPlan Plan,
    BillingCycle BillingCycle,
    bool IsTrial = false
) : ICommand<int>;

// Record Payment
public sealed record RecordPaymentCommand(
    int TenantId,
    decimal Amount,
    int PeriodCount,            // 1–36 (ignored when IsSupplementary=true)
    bool IsSupplementary,       // true = no new period, links to existing
    PaymentMethod PaymentMethod,
    string? TransactionReference = null,
    string? Notes = null
) : ICommand<int>;

// Update Plan/Cycle
public sealed record UpdateSubscriptionCommand(
    int TenantId,
    SubscriptionPlan NewPlan,
    BillingCycle NewBillingCycle
) : ICommand;

// Cancel
public sealed record CancelSubscriptionCommand(
    int TenantId,
    string? Reason = null       // max 1000 chars
) : ICommand;

// Undo Cancellation
public sealed record UndoCancellationCommand(int TenantId) : ICommand;
```

### Response DTOs

```csharp
// Full subscription detail (returned by GetSubscriptionByTenant)
public sealed record SubscriptionDetailDto
{
    public required SubscriptionDto Subscription { get; init; }
    public required List<SubscriptionPeriodDto> Periods { get; init; }
    public required List<PaymentDto> Payments { get; init; }
    public required SubscriptionStatus CurrentStatus { get; init; }
    public required AccessLevel AccessLevel { get; init; }
    public int? DaysUntilExpiry { get; init; }            // [JsonIgnore WhenWritingNull]
    public DateOnly? PaidUntilDate { get; init; }          // [JsonIgnore WhenWritingNull]
    public SubscriptionPeriodDto? CurrentPeriod { get; init; } // [JsonIgnore WhenWritingNull]
    public required UsageInfo Usage { get; init; }
    public decimal? StandardPrice { get; init; }           // [JsonIgnore WhenWritingNull]
    public bool CancelAtPeriodEnd { get; init; }
    public string? CancellationReason { get; init; }       // [JsonIgnore WhenWritingNull]
}

// Cached status (used by middleware)
public sealed record SubscriptionStatusDto
{
    public required SubscriptionStatus Status { get; init; }
    public required AccessLevel AccessLevel { get; init; }
    public required SubscriptionPlan Plan { get; init; }
    public int? DaysRemaining { get; init; }
    public bool IsTrial { get; init; }
}
```

> **Note:** `Periods` and `Payments` in `SubscriptionDetailDto` are populated in full for SuperAdmin only. TenantAdmin receives a filtered view.

---

## Frontend Integration

### Subscription Store

Signal-based reactive state in `SubscriptionStore`:

```typescript
// core/state/subscription.store.ts
@Injectable({ providedIn: "root" })
export class SubscriptionStore {
  // Defaults to restrictive state until first API response (deny-by-default)
  readonly #status = signal<SubscriptionStatus>("Inactive");
  readonly #accessLevel = signal<AccessLevel>("PaymentOnly");
  readonly #daysRemaining = signal<number | null>(null);
  readonly #isTrial = signal(false);

  // Computed signals
  readonly isReadOnly = computed(() => this.#accessLevel() === "ReadOnly");
  readonly isPaymentOnly = computed(() => this.#accessLevel() === "PaymentOnly");
  readonly canEdit = computed(() => this.#accessLevel() === "Full");
}
```

### HTTP Interceptor

`subscriptionStatusInterceptor` reads the middleware headers from every response (including error responses) and updates the store:

```typescript
// core/interceptors/subscription-status.interceptor.ts
export const subscriptionStatusInterceptor: HttpInterceptorFn = (req, next) => {
  const store = inject(SubscriptionStore);
  return next(req).pipe(
    tap({
      next: (event) => {
        if (event instanceof HttpResponse) extractSubscriptionHeaders(event, store);
      },
      error: (error: HttpErrorResponse) => {
        extractSubscriptionHeaders(error, store);
      },
    }),
  );
};
```

Headers parsed: `X-Subscription-Status`, `X-Access-Level`, `X-Days-Remaining`, `X-Is-Trial`.

### UI Components

| Component                       | Location                                                         | Purpose                                        |
| ------------------------------- | ---------------------------------------------------------------- | ---------------------------------------------- |
| `SubscriptionBanner`            | `core/components/subscription-banner/`                           | Warning banner for Overdue/Suspended status    |
| `SubscriptionNotifications`     | `core/components/subscription-notifications/`                    | Bell icon with badge                           |
| `SubscriptionView`              | `features/admin/subscription/subscription-view/`                 | Unified subscription management panel          |
| `SubscriptionRequiredDirective` | `features/admin/subscription/subscription-required.directive.ts` | Disables form elements in ReadOnly/PaymentOnly |
| `SubscriptionUtils`             | `features/admin/subscription/subscription.utils.ts`              | Display functions for labels + severity        |

**SubscriptionRequiredDirective** disables interactive elements when the subscription is not active:

```html
<button pButton label="Kaydet" appSubscriptionRequired (click)="save()"></button>
```

---

## Configuration Reference

Configuration is bound from `appsettings.json` → `SubscriptionOptions`:

```json
{
  "Subscription": {
    "GracePeriodDays": 7,
    "SuspensionPeriodDays": 30,
    "DefaultTrialDays": 30,
    "Pricing": {
      "BasicMonthly": 99.0,
      "ProMonthly": 299.0,
      "EnterpriseMonthly": 999.0,
      "YearlyDiscountPercentage": 15.0
    },
    "Basic": {
      "MaxUsers": 3,
      "MaxProducts": 100,
      "MaxStores": 1,
      "Features": ["BasicReports", "ProductManagement", "StoreManagement"]
    },
    "Pro": {
      "MaxUsers": 10,
      "MaxProducts": 1000,
      "MaxStores": 5,
      "Features": [
        "BasicReports",
        "AdvancedReports",
        "ProductManagement",
        "StoreManagement",
        "InventoryTracking",
        "PurchaseOrders"
      ]
    },
    "Enterprise": {
      "MaxUsers": -1,
      "MaxProducts": -1,
      "MaxStores": -1,
      "Features": [
        "BasicReports",
        "AdvancedReports",
        "ProductManagement",
        "StoreManagement",
        "InventoryTracking",
        "PurchaseOrders",
        "CustomIntegrations",
        "PrioritySupport"
      ]
    }
  }
}
```

> `-1` = Unlimited

**Startup validation** (`SubscriptionOptionsValidator`) ensures:

- Grace period: 1–30 days
- Suspension period: 1–30 days
- Trial days: 1–60 days
- Pricing hierarchy: Basic < Pro < Enterprise
- Features arrays: non-empty

---

## Query Patterns

The `ForTenant()` extension is the canonical helper for subscription queries:

```csharp
// Subscription-level fields only (no periods loaded)
await dbContext.Subscriptions
    .ForTenant(tenantId, PeriodIncludeStrategy.None)
    .SingleOrDefaultAsync();

// Full detail with all periods + their payments
await dbContext.Subscriptions
    .ForTenant(tenantId, PeriodIncludeStrategy.All)
    .SingleOrDefaultAsync();
```

**`PeriodIncludeStrategy`** has exactly two modes:

- `None` — subscription-level fields only
- `All` — all periods + their payments (ordered by PeriodStart ascending)

**Never use `.Take(1)` on period includes** — it can hide the current period when future periods exist.

---

## Scenarios & Edge Cases

### Trial → First Payment

```
Day 0:  CreateSubscription(IsTrial=true)           // DefaultTrialDays = 30
        → Period: 1 Jan – 31 Jan, Amount=0, IsTrial=true
        (PeriodEnd = today.AddDays(30); 31 inclusive days)

Day 31: Trial expired → Status = Inactive (trials skip grace/suspension)

Day 35: RecordPayment(PeriodCount=1, Amount=99)
        → Fair billing: no previous paid period → fresh start from today
        → New Period: 5 Feb – 4 Mar, Amount=99
```

> **Non-trial creation:** `CreateSubscription(IsTrial=false)` does **not** create an initial period.
> The subscription starts in Inactive/PaymentOnly state until the first `RecordPayment` call.

### Grace Period Payment (Continuity)

```
Period: 1 Jan – 31 Jan (GracePeriodEnd = 7 Feb)
Today: 5 Feb (within grace window)

RecordPayment(PeriodCount=1, Amount=99)
→ Fair billing: today ≤ GracePeriodEnd → continuity
→ New Period: 1 Feb – 28 Feb (charges grace days)
```

### Reactivation After Long Gap

```
Last paid period: 1 Jan – 30 Jun 2024 (GracePeriodEnd = 7 Jul 2024)
Today: 20 Jan 2026 (18 months past grace)

RecordPayment(PeriodCount=1, Amount=299)
→ Fair billing: today > GracePeriodEnd → fresh start
→ New Period: 20 Jan – 19 Feb 2026
→ Same Subscription entity — never replaced
```

### Multi-Period Payment

```
RecordPayment(PeriodCount=3, Amount=897)
→ Single Period: 1 Jan – 31 Mar (3 months in one period)
→ One payment (897₺) linked to this period
```

### Supplementary Payment (Upgrade)

```
Period: 1 Jan – 31 Jan, PlanSnapshot=Basic (Payment: 99₺)

Day 15: UpdateSubscription(Plan=Pro) → subscription.Plan changes immediately
Day 15: RecordPayment(IsSupplementary=true, Amount=200)
        → Payment linked to existing period (no new period)
        → Period now has 2 payments: 99₺ + 200₺
```

### CancelAtPeriodEnd

```
CancelSubscription(TenantId=50, Reason="Closing business")
→ subscription.CancelAtPeriodEnd = true

Status timeline:
  today ≤ PeriodEnd  → Active (full access until period ends)
  today > PeriodEnd  → Inactive (directly, skips Overdue/Suspended)

Later: RecordPayment(PeriodCount=1) → auto-resets CancelAtPeriodEnd to false
Later: UndoCancellationCommand     → manually resets without payment
```

### PaymentOnly (Unpaid Non-Trial Period)

```
CreateSubscription(IsTrial=false) → Period created with Amount, no payments
→ Status = Inactive (PaymentOnly)
→ User can log in but only access payment page

RecordPayment(...) → Payment linked to period
→ Status = Active
```

---

## Future Considerations

- **Payment Gateway Integration** — Automated billing with Stripe/Paddle; `CancelAtPeriodEnd` already signals the provider to stop renewals
- **Auto-Renewal Background Job** — Period creation before PeriodEnd, proactive payment reminders
- **Grace Period Extension** — SuperAdmin ability to extend grace for individual tenants
- **Usage-Based Billing** — Metered billing alongside base subscription (e.g., per-image AI processing)
- **Multi-Currency Support** — Currently all amounts are in a single currency; extend `Payment.Amount` with currency code
- **Invoice Generation** — `Payment.InvoiceUrl` field exists but PDF generation is not yet implemented
- **Self-Service Plan Changes** — Allow TenantAdmin to upgrade/downgrade via a payment flow (currently SuperAdmin-only)
- **Webhook Notifications** — Notify external systems on status changes (currently only internal MediatR events)
- **Redis L2 Cache** — `HybridCache` is Redis-ready; add `AddStackExchangeRedisCache()` for multi-instance deployments
