# Subscription & Billing System

Multi-tenant SaaS subscription system with **DB-driven plans**, **module-flag feature gating**, **a price agreed tenant by tenant**, **fair billing**, and **grace / suspension windows**.

> Greenfield rewrite (April 2026). Replaces the legacy fixed-tier (enum-based) plan system.
> **Rev 4 (October 2026):** per-seat pricing was removed. A plan carries no price; what a tenant pays is said by the platform as each of its periods is opened and kept on the period — see [What a period costs](#what-a-period-costs). Seats remain, as the user limit.
> **Rev 3 (October 2026):** modules collapsed to `Core` (the counter: everything) and `Marketplace` (the online orders, ikas); `OrderTracking` (Sipariş Takip, the order panel) joined them on 2026-10-15. A plan is any of them, never none; `Core` is no longer forced into every plan. Gating moved from a per-request pipeline behaviour to one filter per endpoint group — see [Module gating](#module-gating).

---

## Table of Contents

- [Design Principles](#design-principles)
- [Architecture Overview](#architecture-overview)
- [Domain Model](#domain-model)
  - [SubscriptionPlan (catalog)](#subscriptionplan-catalog)
  - [Subscription (aggregate root)](#subscription-aggregate-root)
  - [SubscriptionPeriod (snapshot)](#subscriptionperiod-snapshot)
  - [Payment](#payment)
  - [Enums](#enums)
  - [Status Computation](#status-computation)
- [Pricing & Renewal Math](#pricing--renewal-math)
- [Fair Billing](#fair-billing)
  - [Standard Payments](#standard-payments)
  - [Supplementary Payments](#supplementary-payments)
- [Limits & Feature Gating](#limits--feature-gating)
  - [Module gating](#module-gating)
- [Access Control & Middleware](#access-control--middleware)
- [Caching Strategy](#caching-strategy)
- [API Endpoints](#api-endpoints)
- [Frontend Integration](#frontend-integration)
- [Configuration Reference](#configuration-reference)

---

## Design Principles

| Principle                    | Description                                                                                                                                                                                                                                                                                                                                                                                                            |
| ---------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Price agreed per tenant**    | Nothing computes what a tenant pays. The platform says the amount as it opens each period (`RecordPaymentCommand.Amount`) — `0` for a tenant that pays nothing. A plan carries no price. |
| **DB-driven plans**          | Plans are rows in `SubscriptionPlans`, managed by SuperAdmin. Add/retire plans without code changes.                                                                                                                                                                                                                                                                                                                   |
| **Module flags, not tiers**  | `[Flags] TenantModules` bitmask defines feature access. Plans pick a module set; tenants inherit it.                                                                                                                                                                                                                                                                                                                   |
| **Per-tenant overrides**     | `Subscription.ProductLimitOverride` lets one tenant hold more products than its plan allows by default. |
| **Status = Computed**        | Status is never stored — always derived from period dates and payment state.                                                                                                                                                                                                                                                                                                                                           |
| **Single Subscription**      | Each tenant has exactly one row in `Subscriptions` (unique index on `TenantId`).                                                                                                                                                                                                                                                                                                                                       |
| **Fair Billing**             | Customers are never charged for service they couldn't use. Grace windows continue the cycle; gaps are forgiven.                                                                                                                                                                                                                                                                                                        |
| **Period Snapshots**         | Each `SubscriptionPeriod` immutably snapshots plan, modules and seats, beside the amount agreed for it. |
| **Soft Lock Over Hard Lock** | Users are never fully blocked from logging in or viewing their subscription/payment status, even when Inactive.                                                                                                                                                                                                                                                                                                        |
| **VIP Bypass**               | Tenants flagged `IsVip = true` on the `Tenant` entity bypass **all** subscription enforcement. Status is still computed and returned in headers/DTOs, but the middleware never restricts access. VIP is a business-relationship flag — `CancelAtPeriodEnd` does **not** remove VIP access; only SuperAdmin removing `IsVip` restores normal enforcement. Managed via `PUT /api/tenants/{id}/vip` (`SuperAdminPolicy`). |

---

## Architecture Overview

```
SubscriptionPlan (1)──(N) Subscription (1:1) Tenant
                                │
                                └──(N) SubscriptionPeriod (1)──(N) Payment
```

- A **`SubscriptionPlan`** is a template (name, modules, default product limit).
- A **`Subscription`** binds a tenant to a plan and stores per-tenant overrides + seat count + billing cycle.
- A **`SubscriptionPeriod`** is the unit of billing: each payment that opens a new cycle creates a fresh period, snapshotting the plan/modules/seats at the moment of payment, at the amount agreed for it.
- A **`Payment`** is the single money-journal row for any cash received from a tenant. A `Purpose` discriminator says what it was for: **subscription** payments (standard or supplementary) are linked to a `SubscriptionPeriod`; **credit-purchase** payments (AI Studio prepaid packages) carry `Purpose = CreditPurchase`, have a **null** `SubscriptionPeriodId`, and are instead linked from `CreditLot.PaymentId`. The null period keeps credit purchases out of period-scoped subscription payment history.

Reactivation after lapse adds a new `SubscriptionPeriod` to the existing subscription — never a new `Subscription` row. Plan changes update the FK on `Subscription` and take effect for future periods only; existing snapshots are immutable.

---

## Domain Model

### SubscriptionPlan (catalog)

`Domain/Subscriptions/SubscriptionPlan.cs` — `BaseAuditableEntity<int>`. SuperAdmin-managed catalog row.

| Property              | Type            | Description                                                                                             |
| --------------------- | --------------- | ------------------------------------------------------------------------------------------------------- |
| `Id`                  | `int`           | Primary key                                                                                             |
| `Name`                | `string` (≤100) | Display label (e.g. `"Basic"`, `"Online only"`) — free-form, no enum                                     |
| `EnabledModules`      | `TenantModules` | Any of `Core`, `Marketplace`, `OrderTracking`. Stored as given; the validators refuse `None`.                          |
| `DefaultProductLimit` | `int?`          | Default product cap. `null` = unlimited                                                                 |
| `IsActive`            | `bool`          | When `false`, plan can no longer be assigned to new subscriptions (existing subscriptions keep working) |

Plans are **soft-deactivated** rather than deleted to preserve `PlanIdSnapshot` history on past periods.

### Subscription (aggregate root)

`Domain/Subscriptions/Subscription.cs` — `BaseAuditableEntity<int>, ITenantEntity`. Encapsulated; private setters with intention-revealing methods (`UpdatePlan`, `SetProductLimitOverride`, `ChangeSeatCount`, `Cancel`, `UndoCancellation`, `CreatePeriodForPayment`).

| Property               | Type                | Description                                                                                                                                                                 |
| ---------------------- | ------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Id`                   | `int`               | Primary key                                                                                                                                                                 |
| `TenantId`             | `int`               | FK to `Tenant` — **unique index** enforces 1:1                                                                                                                              |
| `PlanId`               | `int`               | FK to current `SubscriptionPlan`                                                                                                                                            |
| `Plan`                 | `SubscriptionPlan?` | Navigation — eagerly loaded by `SubscriptionQueryExtensions.ForTenant(...)` (always materialized)                                                                           |
| `BillingCycle`         | `BillingCycle`      | `Monthly` (1) or `Yearly` (12) — int value = months per cycle                                                                                                               |
| `StartedAt`            | `DateOnly`          | Date subscription was first activated (immutable `init`)                                                                                                                    |
| `SeatCount`            | `int`               | User seats — tenant cannot have more active users than this. A limit, not a price                                                                                           |
| `ProductLimitOverride` | `int?`              | Per-tenant override. `null` → fall back to `Plan.DefaultProductLimit`                                                                                                       |
| `CancelAtPeriodEnd`    | `bool`              | When `true`, skips grace/suspension on expiry → goes directly to `Inactive`. Auto-reset by new payment.                                                                     |
| `CancellationReason`   | `string?`           | Operator note (≤1000)                                                                                                                                                       |
| `Periods`              | read-only list      | All billing periods (encapsulated)                                                                                                                                          |

**Effective resolution helpers:**

| Method                       | Returns                                                                                                           |
| ---------------------------- | ----------------------------------------------------------------------------------------------------------------- |
| `GetEffectiveProductLimit()` | `ProductLimitOverride ?? Plan.DefaultProductLimit` (`null`=unlim.)                                                |
| `GetEffectiveModules()`      | `Plan?.EnabledModules ?? TenantModules.None` — the plan's modules, nothing added                                  |

### SubscriptionPeriod (snapshot)

`Domain/SubscriptionPeriods/SubscriptionPeriod.cs` — billing-cycle snapshot.

| Property                        | Type            | Description                                                            |
| ------------------------------- | --------------- | ---------------------------------------------------------------------- |
| `Id`                            | `int`           | Primary key                                                            |
| `SubscriptionId`                | `int`           | FK to parent `Subscription`                                            |
| `PeriodStart`                   | `DateOnly`      | Inclusive start                                                        |
| `PeriodEnd`                     | `DateOnly`      | Inclusive end                                                          |
| `GracePeriodEnd`                | `DateOnly`      | `PeriodEnd + GracePeriodDays`                                          |
| `Amount`                        | `decimal(18,2)` | Charged amount for this period                                         |
| `PlanIdSnapshot`                | `int`           | Plan at moment of period creation                                      |
| `EnabledModulesSnapshot`        | `TenantModules` | The plan's modules at creation                                         |
| `SeatCountSnapshot`             | `int`           | Seats at creation                                                      |
| `IsTrial`                       | `bool`          | `true` for `Amount=0` trial period (no payment required)               |
| `Payments`                      | `List<Payment>` | Standard payment that opened this period + any supplementary tops      |

Snapshots are immutable historical records — neither plan changes nor override edits ever mutate past periods.

### Payment

`Domain/Payments/Payment.cs` — `BaseAuditableEntity<int>, ITenantEntity`.

| Property               | Type             | Description                                                                                                                     |
| ---------------------- | ---------------- | ------------------------------------------------------------------------------------------------------------------------------- |
| `Id`                   | `int`            | Primary key                                                                                                                     |
| `TenantId`             | `int`            | FK to paying tenant                                                                                                             |
| `Purpose`              | `PaymentPurpose` | What the money was for: `Subscription` (default) or `CreditPurchase` (AI Studio prepaid package)                                |
| `Amount`               | `decimal(18,2)`  | Charged / received amount **in TRY**                                                                                            |
| `PaidAt`               | `DateTimeOffset` | Receipt timestamp (UTC offset preserved)                                                                                        |
| `PaymentMethod`        | `PaymentMethod`  | `Manual` / `BankTransfer` / `CreditCard`                                                                                        |
| `TransactionReference` | `string?`        | Bank dekont / gateway tx — used for idempotency (unique per tenant). **Required for `BankTransfer`**, ≤ 100 chars               |
| `InvoiceUrl`           | `string?`        | URL to invoice PDF (future)                                                                                                     |
| `Notes`                | `string?`        | Operator notes                                                                                                                  |
| `SubscriptionPeriodId` | `int?`           | FK to the period this payment belongs to. Set for `Subscription` payments; **null** for `CreditPurchase` payments (which link via `CreditLot.PaymentId` instead) |

### Enums

```csharp
// Domain/Subscriptions/TenantModules.cs
[Flags]
public enum TenantModules
{
    None        = 0,       // never a valid plan — the validators refuse it
    Core        = 1 << 0,  // the counter: every screen of the product, RFID and AI Studio included
    Marketplace = 1 << 1,  // the online orders — ikas (docs/marketplace/IKAS-INTEGRATION.md)
    OrderTracking = 1 << 2, // Sipariş Takip — the order panel (docs/order-tracking/ORDER-TRACKING.md)
}

public enum BillingCycle
{
    Monthly = 1,   // value = months per cycle
    Yearly  = 12,
}

// Computed at runtime — NEVER stored
public enum SubscriptionStatus { Active, Overdue, Suspended, Inactive }

public enum AccessLevel { Full, ReadOnly, PaymentOnly }

public enum PaymentMethod { Manual = 0, BankTransfer = 1, CreditCard = 2 }

// Domain/Payments/PaymentPurpose.cs — what a Payment was collected for (money-journal discriminator)
public enum PaymentPurpose { Subscription = 0, CreditPurchase = 1 }
```

> **The plan editor sends and reads modules as a list of names** (`["Core", "Marketplace"]`, via `TenantModulesExtensions.Split` / `Combine`) — a `[Flags]` enum written whole is one comma-separated string the OpenAPI document cannot describe. Nothing ticked is an empty list, which the validator refuses with a sentence; `SubscriptionPlan` itself refuses `None` for every other path in. The former `Rfid`, `Ecommerce`, `EInvoice`, `Accounting` and `AiStudio` flags were folded into `Core`, with every stored plan and period rewritten to `Core`.

> **AI Studio credits are a separate billing axis.** The `Core` module only gates access; actual image generation is paid for from a **prepaid credit wallet** that is fully independent of subscription billing (own entities, FIFO lots, ledger). See [AI-STUDIO-SYSTEM.md](ai-studio/AI-STUDIO-SYSTEM.md).

### Status Computation

`Subscription.GetStatusSnapshot(suspensionBufferDays, referenceDate)` is the **single source of truth**. Returns `SubscriptionStatusSnapshot(Status, AccessLevel, DaysRemaining, IsTrial, CurrentPeriod)`.

> **VIP bypass (enforcement-only):** When `Tenant.IsVip = true`, `SubscriptionStatusDto.EffectiveAccessLevel()` reads `Full` regardless of the computed status below, and every gate enforces that level — `SubscriptionStatusMiddleware`, and the price boards that never pass through it (`MayRead()`). `GetStatusSnapshot` still runs and its result is included in response headers and DTOs — VIP only suppresses enforcement, not visibility.

```text
Decision flow (first match wins):
─────────────────────────────────
1. No current period                                  → Inactive   / PaymentOnly
2. Non-trial period with no payments                  → Inactive   / PaymentOnly
3. Trial period and date > PeriodEnd                  → Inactive   / PaymentOnly  (trials skip grace)
4. CancelAtPeriodEnd and date > PeriodEnd             → Inactive   / PaymentOnly  (clean exit, skip grace)
5. date ≤ PeriodEnd                                   → Active     / Full
6. date ≤ GracePeriodEnd                              → Overdue    / Full
7. date ≤ GracePeriodEnd + SuspensionPeriodDays       → Suspended  / ReadOnly
8. else                                               → Inactive   / PaymentOnly
```

`DaysRemaining` is the count to the **next status transition** (PeriodEnd → GracePeriodEnd → suspension end), or `null` for `Inactive`.

---

## Pricing & Renewal Math

### What a period costs

Nothing computes it. Every tenant is on a price of its own, so `RecordPaymentCommand.Amount` is the platform admin's to say for both kinds of payment, and the server records it as said:

- **Standard** — opens `PeriodCount` periods at `Amount`, kept on the period and on its payment. `0` is a tenant that pays nothing. A missing amount is refused (`Subscription.Payment.AmountRequired`): an amount left out is not a period given free.
- **Supplementary** — `Amount > 0`, added to the latest period.

The payment form's amount box arrives empty for the same reason — a box that arrives filled is saved by habit.

**A period at `0` is still recorded with a payment of `0`.** That row is deliberate. Whether a non-trial period stands is asked as "does it have a payment" in more than one place — `Subscription.GetLatestValidPeriod`, the SQL status filters of `GetAllTenantsQuery`, the double-submit guard — so a period with no payment row would read as inactive in each of them. Never open a zero-amount period without its payment, and never special-case a tenant that pays nothing in a reader.

**Seats are a limit, not a price.** `Subscription.SeatCount` caps active users (`ISubscriptionLimitService.CanAddUserAsync`) and prices nothing. `BillingCycle` is only the unit periods are counted in: months or years.

---

## Fair Billing

The fair-billing **start-date** decision lives in `Subscription.GetNextPeriodStart(today)` — the single source of truth called by both `CreatePeriodForPayment` (when a payment mints the period) and `GetSubscriptionByTenantQuery` (to fill the client payment-preview, see below). It returns a `NextPeriodStart(Date, IsFreshStart)` value. `CreatePeriodForPayment(amount, periodCount, gracePeriodDays, today)` wraps it with the period-length math and keeps the amount as given.

### Standard Payments

| Scenario              | Condition                           | Period Start               | Reason                                |
| --------------------- | ----------------------------------- | -------------------------- | ------------------------------------- |
| **First payment**     | No previous paid/trial period       | `today`                    | Service starts on payment day         |
| **Renewal in service** | `today ≤` the last period's served-through day | `lastPeriod.PeriodEnd + 1` | Continuity — keep their billing cycle |
| **Late reactivation** | `today >` that day                  | `today`                    | Fresh start — the gap is forgiven     |

**Served through** is `GracePeriodEnd` for a paid period, but `PeriodEnd` for a **trial** or a subscription
**cancelled at period end**: those get no grace window (they are Inactive the day after `PeriodEnd`), so
continuing their cycle would bill the tenant for the days it was locked out. A trial converted five days
after it ended starts the day it is paid, though the trial row carries a `GracePeriodEnd` too.

```text
PeriodEnd = PeriodStart + (BillingCycle months × periodCount) − 1 day
GracePeriodEnd = PeriodEnd + GracePeriodDays
```

A new-period payment **resets** `CancelAtPeriodEnd` (= "the operator decided to continue") — inside
`CreatePeriodForPayment`, after the start has been worked out from it.

**One payment opens three years at most** (`Subscription.MaxPeriodsPerPayment`: 36 monthly periods, 3 yearly).
The validator caps `PeriodCount` at 36 without knowing the cycle; the handler refuses more than the cycle allows
with `Subscription.Payment.PeriodCountTooLarge`, the bound the payment dialog already applies.

### Supplementary Payments

Set `IsSupplementary = true` in `RecordPaymentCommand`:

- No new period is created.
- Payment is linked to the latest existing period (`OrderByDescending(PeriodStart)`).
- Caller supplies `Amount` (required, > 0).
- Use case: upgrade price difference, partial payment, retroactive top-up.
- Returns `NoPeriodToSupplement` when the subscription has no periods yet.
- **Does not** reset `CancelAtPeriodEnd` (only standard payments do).

### Payment Preview (client)

The payment-record UI previews the next period's start/end dates, and what the typed amount comes to per month, live as the operator types the amount and the period count. To stop that preview from drifting from what a payment actually does, the grace-vs-fresh-start decision is **server-computed**: `GetSubscriptionByTenantQuery` exposes `NextPeriodStartDate` and `IsNextPeriodFreshStart` on `SubscriptionDetailDto` (both from `GetNextPeriodStart(today)`). The client reads those and only projects the end date forward locally (`start + BillingCycle months × periodCount − 1 day`) — it no longer re-derives the forgiveness rule, so the preview and `RecordPaymentCommand` cannot diverge.

---

## Limits & Feature Gating

Two orthogonal concerns:

1. **Numeric limits** (seats, products) — enforced by `ISubscriptionLimitService` in command handlers.
2. **Module access** — enforced once per endpoint group, never inside a handler. See [Module gating](#module-gating).

```csharp
public interface ISubscriptionLimitService
{
    Task<LimitCheckResult> CanAddUserAsync(int tenantId);     // current users < SeatCount
    Task<LimitCheckResult> CanAddProductAsync(int tenantId);  // null limit = unlimited
    Task<UsageInfo> GetCurrentUsageAsync(int tenantId);       // returns counts + effective limits
}

public sealed record LimitCheckResult(bool IsAllowed, int CurrentCount, int? Limit);
public sealed record SubscriptionLimits(int SeatCount, int? ProductLimit);
public sealed record UsageInfo(int UserCount, int ProductCount, int StoreCount, SubscriptionLimits Limits);
```

> **Note**: there is no store limit. `StoreCount` is reported for UI but never enforced.

**Limit checks are explicit in handlers**, not in a pipeline behavior:

```csharp
var check = await limitService.CanAddProductAsync(tenantId);
if (!check.IsAllowed)
    return Result.Failure<int>(SubscriptionErrors.ProductLimitReached(check.CurrentCount, check.Limit));
```

### Module gating

Every endpoint group declares the module it belongs to, and one filter enforces it:

| Piece | Where | What it does |
| --- | --- | --- |
| `static virtual TenantModules RequiredModule` | `Api/Common/IEndpointGroup.cs` | Defaults to `Core`. A group opts out with `None` or names another module — or several (`Marketplace \| OrderTracking`, the ikas connection), opening to a plan with **any** of them. |
| `ModuleGateEndpointFilter` | `Api/Common/ModuleGateEndpointFilter.cs` | Added by `MapEndpoints()` to every group whose module is not `None`. Passes a request with no `TenantId` (SuperAdmin, anonymous — their own policies decide), and any endpoint open to anyone (`.AllowAnonymous()`, e.g. a product's public QR page — it answers a stranger with no session, so it cannot refuse a signed-in one for its own tenant's plan); otherwise reads the cached `ISubscriptionStatusService` and answers **403** when `EffectiveModules()` lacks the module — the plan's modules, a VIP tenant's included (see below). The profile's `enabledModules`, which the menu and route guards read, is the same call. |
| `ModuleAccess.NotEnabled(module)` | `Application/Common/ModuleAccess.cs` | The one module → error map: `Core` → `Subscription.Module.CoreNotEnabled`, `Marketplace` → `Marketplace.Access.ModuleNotEnabled`, `OrderTracking` → its own; a group of several answers with the first's. A module without an entry throws, and a test enumerates the enum so a new module cannot ship without its error. |

**A plan in use can gain modules, never lose them** (`SubscriptionPlan.Update.ModuleInUse`, 409): an edit reaches every tenant on the plan at once, and a lost module closes its screens for all of them. A downgrade is a new plan and a move. **Self-registration starts on the oldest active plan that includes `Core`** (`SubscriptionPlanResolver`) — plans carry no price to rank by, and an online-orders-only plan would open a new jeweler's trial with the counter locked.

**`None` is only for the account itself**, which every plan keeps — identity and users, notifications, stores, the subscription, platform tooling — and for the invoicing settings, which the counter and the online orders share. Everything else is `Core` by default, so a new group is gated without anyone remembering to. Never gate per request (a marker interface, a pipeline behaviour, a check in a handler): whatever does not opt in stays open.

**`Stores` is the one group gated in two halves.** Reading the branches stays `None` — every plan assigns users to one, and a store keeper or a seller cannot be created without choosing it, so `LookupData` reads the list on every plan. Adding, renaming and closing one is the counter's: a branch holds stock and opens a kasa, and a tenant that bought only the online orders keeps the one it was opened with. The write sub-group in `Stores.Map` carries its own `ModuleGateEndpointFilter(Core)`; `StoresModuleGateTests` calls the real endpoints, since the group-level test cannot see a sub-group's filter. The menu row (`admin-stores`) and the `/admin/stores` route sit in the counter's group: gone from the menu on a plan without `Core`.

**VIP never adds a module.** VIP is a business-relationship flag that lifts what the *subscription* restricts — the access level, the payment banner — and nothing the *plan* includes: a module is what the tenant was given, not a payment state. `EffectiveModules()` reads the plan alone, so a VIP tenant on the counter's plan has the counter and its online-orders row is locked, as for any tenant. (Until 2026-10-14 a VIP opened every module, plan or none, so a VIP on a counter-only plan saw the online orders open; `AVipTenant_KeepsItsPlansModules_AndNoOther` pins the rule now.) A VIP tenant needs a plan on file to have any module at all.

**Frontend mirror** (UX only — the filter is the boundary). `SessionStore.canUseModule(m)` restates the filter's rule; `moduleGuard(m)` guards the counter's route group, `/order-tracking` and `/marketplace` (the last two of which `tenantRoleGuard` also keeps to a tenant's own people, as its endpoints' `AnyTenantRolePolicy` does — a platform admin passes the module gate but has no tenant), sending a refused session to `SessionStore.landingPath` (`/home`, else `/order-tracking`, else `/marketplace/ikas`, else `/profile` — never a loop); the menu treats the two kinds of plan differently (`applyPlan` in `menu-items.ts`): a plan that holds `Core` — everything — keeps a missing module's rows, locked, and a heading whose every row is locked is drawn as that one locked row, with nothing under it; a plan without `Core` sees **only its own rows** — no lock, no heading left over nothing, no empty section (so no stray divider). **Anything loaded at startup must ask `canUseModule` first**, or a Marketplace-only session opens on a row of 403 toasts — rules in `.claude/rules/frontend.md`.

**Downgrade follows the grandfather rule**: existing data is preserved (never deleted), viewing/editing existing resources is always allowed, only new additions are blocked when the new limit would be exceeded.

---

## Access Control & Middleware

### Access Levels by Status

| Status        | Login | View Data      | Edit Data | Add New | Payment Page                                                                     |
| ------------- | ----- | -------------- | --------- | ------- | -------------------------------------------------------------------------------- |
| **Active**    | ✅    | ✅             | ✅        | ✅      | ✅                                                                               |
| **Overdue**   | ✅    | ✅             | ✅        | ✅      | ✅ (+ banner)                                                                    |
| **Suspended** | ✅    | ✅ (read-only) | ❌        | ❌      | ✅                                                                               |
| **Inactive**  | ✅    | ❌             | ❌        | ❌      | ⚠️ payment recording is currently SuperAdmin-only — tenants must contact support |
| **VIP**       | ✅    | ✅             | ✅        | ✅      | ✅ (no banner shown, regardless of underlying status)                            |

> **VIP overrides all status rows.** When `Tenant.IsVip = true`, enforcement is fully skipped — the tenant always has Full access and no banners are shown, even if the underlying computed status is Suspended or Inactive.

### Status Lifecycle Timeline

```
                Grace (cfg)            Suspension (cfg)
   PeriodEnd ─────────────────────────────────────────────────→ Inactive
       │                  │                       │                  │
    Active             Overdue                Suspended          Inactive
   (Full)           (Full + banner)          (ReadOnly)       (PaymentOnly)
```

Trial periods and `CancelAtPeriodEnd` subscriptions skip the Overdue/Suspended windows entirely and become Inactive the day after `PeriodEnd` (status flips when `today > PeriodEnd`).

### Middleware Flow

`Api/Middleware/SubscriptionStatusMiddleware.cs` runs for every authenticated tenant request:

```
Request
  ├─ CORS preflight / favicon? → pass through
  ├─ Unauthenticated or no TenantId (SuperAdmin)? → pass through
  ├─ Fetch status from ISubscriptionStatusService (cached)
  ├─ Append X-Subscription-* and X-Is-Vip headers (only when status is available — skipped on cache/DB failure)
  ├─ Whitelisted path? → pass through
  ├─ Status fetch failed? → 503 Service Unavailable
  └─ Enforce access policy at status.EffectiveAccessLevel() — Full for a VIP, whatever the computed status:
       ├─ Full        → next
       ├─ ReadOnly    → allow GET/HEAD on read-only paths, else 403 (Subscription.Suspended.WriteAttempt)
       └─ PaymentOnly → 402 Payment Required (Subscription.Inactive)
```

**Whitelisted paths** (always accessible): `/api/subscriptions`, `/api/users/login`, `/api/users/register`, `/api/users/profile`, `/api/users/change-password` (a security act is never gated by billing), `/api/users/logout`, `/api/impersonation`, `/swagger/`, `/api/pricescreens/screen` (a TV decides its own pause).

**Read-only paths** (allowed on GET/HEAD when Suspended): `/api/products`, `/api/stores`, `/api/users`, `/api/subscriptions`, `/api/tenantcategorysettings`, `/api/pricescreens/live`, `/api/marketplace` — the online orders, all a Marketplace-only tenant has to read; connecting or removing the store is a write and stays closed — `/api/order-tracking` and `/api/integrations/ikas`, the same for the order panel, and `/api/invoicing`, how the tenant invoices.

### Response Headers

Every authenticated tenant response includes:

| Header                  | Values                                          |
| ----------------------- | ----------------------------------------------- |
| `X-Subscription-Status` | `Active` / `Overdue` / `Suspended` / `Inactive` |
| `X-Access-Level`        | `Full` / `ReadOnly` / `PaymentOnly`             |
| `X-Days-Remaining`      | int (omitted for `Inactive`)                    |
| `X-Is-Trial`            | `true` / `false`                                |
| `X-Is-Vip`              | `true` / `false`                                |

---

## Caching Strategy

`Infrastructure/Services/Subscriptions/CachedSubscriptionStatusService.cs` uses **HybridCache** (L1 in-memory + optional L2 distributed).

- **Cache key**: `subscription:status:{tenantId}`
- **TTL**: `min(24 h, time-until-midnight-UTC)` — guarantees date-boundary transitions are detected even without an event
- **Stampede protection**: HybridCache coalesces concurrent fetches for the same key
- **Invalidation**: pure key-based via `cache.RemoveAsync("subscription:status:{tenantId}")`. Triggered by `InvalidateSubscriptionCacheHandler` when `SubscriptionStatusChangedEvent` is published from any state-mutating command (create, payment, update, cancel, undo, change-seat-count). `UpdateSubscriptionPlanCommand` (editing a plan's own `EnabledModules`/limit) fans this out to every tenant currently bound to that plan — it looks up all affected `TenantId`s and calls `NotifyChangedAsync` for each, so a plan edit takes effect immediately instead of waiting for the midnight TTL fallback. **No cache tags are used for the status entry.** The separate `SubscriptionPlans` list cache uses the `CacheTags.SubscriptionPlans` tag and is invalidated on plan create/update/set-active.

```text
RecordPaymentCommandHandler.SaveChangesAsync()
  → statusChangeNotifier.NotifyChangedAsync(tenantId)
    → MediatR publishes SubscriptionStatusChangedEvent
      → cache.RemoveAsync("subscription:status:{tenantId}")
```

---

## API Endpoints

All endpoints under `/api/subscriptions` (subscription management) and `/api/subscriptionplans` (catalog).

### Subscription endpoints

| Method | Route                                  | Auth                            | Description                                                                                                                                                                                                                    |
| ------ | -------------------------------------- | ------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| GET    | `/api/subscriptions/tenant/{id}`       | TenantAdmin (own) or SuperAdmin | Full subscription details. **TenantAdmin: `{id}` is silently overridden to caller's tenant** (cannot view other tenants); `Periods` and `CancellationReason` are returned **only for SuperAdmin** (empty/null for TenantAdmin) |
| GET    | `/api/subscriptions/usage/{id}`        | TenantAdmin (own) or SuperAdmin | Current resource usage vs effective limits. **TenantAdmin: `{id}` is silently overridden to caller's tenant**                                                                                                                  |
| POST   | `/api/subscriptions`                   | SuperAdmin                      | Create subscription. Creates an **initial trial period only when `IsTrial=true`**; for paid subscriptions the first period is created by the first `RecordPayment` call                                                        |
| POST   | `/api/subscriptions/record-payment`    | SuperAdmin                      | Record manual payment (standard or supplementary). Self-service tenant payments are not yet exposed                                                                                                                            |
| POST   | `/api/subscriptions/update`            | SuperAdmin                      | Patch plan / cycle / seat count / product-limit override (null fields ignored)                                                                                                                              |
| POST   | `/api/subscriptions/change-seat-count` | SuperAdmin                      | Change seat count (cannot drop below active users)                                                                                                                                                                             |
| POST   | `/api/subscriptions/cancel`            | SuperAdmin                      | Schedule cancel-at-period-end                                                                                                                                                                                                  |
| POST   | `/api/subscriptions/undo-cancellation` | SuperAdmin                      | Revert pending cancellation                                                                                                                                                                                                    |

> A subscription is also created **atomically with the tenant itself** by `POST /api/Tenants`
> (`CreateTenantCommand` → `TenantProvisioningService`, SuperAdmin) — trial or paid, with explicit plan,
> billing cycle, and seat count — so a tenant never exists without a subscription. The self-service
> register flow does the same with a Monthly trial on the oldest active plan with `Core`, but is disabled while
> `Registration:Enabled=false`.

### SubscriptionPlan endpoints (SuperAdmin only)

| Method | Route                                    | Description                         |
| ------ | ---------------------------------------- | ----------------------------------- |
| GET    | `/api/subscriptionplans`                 | List all plans                      |
| POST   | `/api/subscriptionplans`                 | Create plan                         |
| PUT    | `/api/subscriptionplans/{id}`            | Update plan                         |
| POST   | `/api/subscriptionplans/{id}/set-active` | Activate / deactivate (soft-retire) |

### VIP management (SuperAdmin only)

Endpoint lives under `/api/tenants`, not `/api/subscriptions`. VIP is a business-relationship flag, not a billing concept.

| Method | Route                   | Auth       | Description                                                                                                                 |
| ------ | ----------------------- | ---------- | --------------------------------------------------------------------------------------------------------------------------- |
| PUT    | `/api/tenants/{id}/vip` | SuperAdmin | Set or clear `Tenant.IsVip`. Immediately invalidates the subscription status cache so the next request reflects the change. |

**Cache invalidation:** `SetTenantVipCommandHandler` calls `ISubscriptionStatusService.InvalidateCacheAsync(tenantId)` directly after persisting the flag change.

### Command Signatures

```csharp
public sealed record CreateSubscriptionCommand(
    int TenantId,
    int PlanId,
    BillingCycle BillingCycle,
    int SeatCount,
    int? ProductLimitOverride,
    bool IsTrial = false
) : ICommand<int>;

public sealed record RecordPaymentCommand(
    int TenantId,
    int PeriodCount,                   // 1–36 (ignored when IsSupplementary=true)
    bool IsSupplementary,
    PaymentMethod PaymentMethod,
    decimal? Amount = null,            // required: what the periods cost (>= 0), or the top-up (> 0) when IsSupplementary
    string? TransactionReference = null,
    string? Notes = null
) : ICommand<int>;

public sealed record UpdateSubscriptionCommand(
    int TenantId,
    int? NewPlanId,
    BillingCycle? NewBillingCycle,
    int? NewSeatCount,
    int? ProductLimitOverride
) : ICommand;
// Pure PATCH semantics: any null field is ignored (left unchanged).
// The product-limit override cannot currently be cleared
// via this command — once set, only a non-null new value replaces it.

public sealed record ChangeSeatCountCommand(int TenantId, int NewSeatCount) : ICommand;
public sealed record CancelSubscriptionCommand(int TenantId, string? Reason = null) : ICommand;
public sealed record UndoCancellationCommand(int TenantId) : ICommand;

public sealed record CreateSubscriptionPlanCommand(
    string Name,
    IReadOnlyList<TenantModules> EnabledModules,      // by name; folded to the stored flags by Combine()
    int? DefaultProductLimit
) : ICommand<int>;

public sealed record UpdateSubscriptionPlanCommand(
    int Id,
    string Name,
    IReadOnlyList<TenantModules> EnabledModules,
    int? DefaultProductLimit
) : ICommand;

public sealed record SetSubscriptionPlanActiveCommand(int Id, bool IsActive) : ICommand;
```

### Response DTOs

```csharp
public sealed record PlanInfoDto
{
    public required int PlanId { get; init; }
    public required string PlanName { get; init; }
    public required IReadOnlyList<TenantModules> EnabledModules { get; init; } // by name, never "Core, Marketplace"

    public static PlanInfoDto Of(Subscription subscription);          // the one way it is built
}

public sealed record SubscriptionDetailDto
{
    // Subscription core
    public required int Id { get; init; }
    public required PlanInfoDto Plan { get; init; }
    public required BillingCycle BillingCycle { get; init; }
    public required int SeatCount { get; init; }
    public int? EffectiveProductLimit { get; init; }
    public int? ProductLimitOverride { get; init; }

    // Status
    public required SubscriptionStatus CurrentStatus { get; init; }
    public required AccessLevel AccessLevel { get; init; }
    public int? DaysUntilExpiry { get; init; }
    public DateOnly? PaidUntilDate { get; init; }
    public SubscriptionPeriodDto? CurrentPeriod { get; init; }

    // History
    public required List<SubscriptionPeriodDto> Periods { get; init; } // SuperAdmin only — empty for TenantAdmin
    public required List<PaymentDto> Payments { get; init; }
    public required UsageInfoDto Usage { get; init; }

    // Cancellation
    public bool CancelAtPeriodEnd { get; init; }
    public string? CancellationReason { get; init; }                   // SuperAdmin only

    // VIP
    public bool IsVip { get; init; }                                   // mirrors Tenant.IsVip
}

public sealed record SubscriptionPeriodDto
{
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public required decimal Amount { get; init; }
    public required int PlanIdSnapshot { get; init; }
    public required IReadOnlyList<TenantModules> EnabledModulesSnapshot { get; init; } // SubscriptionPeriodMappingConfig splits the stored flags
    public required int SeatCountSnapshot { get; init; }
    public required bool IsTrial { get; init; }
}

public sealed record UsageInfoDto
{
    public required int UserCount { get; init; }
    public required int ProductCount { get; init; }
    public required int StoreCount { get; init; }
    public required PlanInfoDto Plan { get; init; }
    public required SubscriptionLimitsDto Limits { get; init; }
}

public sealed record SubscriptionStatusDto
{
    public required SubscriptionStatus Status { get; init; }
    public required AccessLevel AccessLevel { get; init; }
    public PlanInfoDto? Plan { get; init; }
    public int? DaysRemaining { get; init; }
    public bool IsTrial { get; init; }
    public bool IsVip { get; init; }                                   // mirrors Tenant.IsVip
}
```

---

## Frontend Integration

### State

`SubscriptionStore` (`core/state/subscription.store.ts`) — signal-based reactive store fed by the response interceptor. Defaults to a deny-by-default state until the first response arrives.

```typescript
// Status, accessLevel, daysRemaining, isTrial and isVip arrive together on one response,
// so they are held as ONE signal — they can never be observed half-applied.
const UNKNOWN_SUBSCRIPTION = {
  status: "Inactive",
  daysRemaining: null,
  accessLevel: "PaymentOnly",
  isTrial: false,
  isVip: false,
};

@Service()
export class SubscriptionStore {
  readonly #state = signal(UNKNOWN_SUBSCRIPTION);
  readonly isVip = computed(() => this.#state().isVip);

  // VIP overrides: full access regardless of the underlying AccessLevel
  readonly isReadOnly = computed(() => this.#accessLevel() === "ReadOnly" && !this.isVip());
  readonly isPaymentOnly = computed(() => this.#accessLevel() === "PaymentOnly" && !this.isVip());
  readonly canEdit = computed(() => this.#accessLevel() === "Full" || this.isVip());

  // Banner and notification are driven by STATUS, not access level. No banners for VIP tenants.
  readonly showPaymentBanner = computed(() => /* Suspended | Inactive */);
  readonly showNotification = computed(() => /* Active&&days<=5 | Overdue | Suspended | Inactive */);

  // Restrictive defaults on logout too, so the next session can't inherit the previous
  // user's access level before its first response lands.
  reset(): void { this.#state.set(UNKNOWN_SUBSCRIPTION); }
}
```

### Interceptor

`subscriptionStatusInterceptor` reads `X-Subscription-*` headers and `X-Is-Vip` from every response (including errors) and updates the store via `updateSubscriptionState(status, accessLevel, daysRemaining, isTrial, isVip)`.

### UI Components

| Component                       | Purpose                                              |
| ------------------------------- | ---------------------------------------------------- |
| `SubscriptionBanner`            | Warning banner for `Overdue` / `Suspended`           |
| `NotificationBell` (`core/layout/notification-bell`) | Merged bell — subscription status section (TenantAdmin only) rendered above the transfer-request notification list, one shared badge/popover (formerly a separate `SubscriptionNotifications` bell) |
| `SubscriptionAlert` (`core/layout/subscription-alert.ts`) | View model turning subscription state into a severity, an icon and localized copy. Shared by `NotificationBell` and `SubscriptionBanner` so the bell's dot colour and the banner cannot disagree. `SubscriptionStore` holds state only. |
| `SubscriptionView`              | Unified subscription management panel                |
| `subscription-plans` (platform) | SuperAdmin CRUD for `SubscriptionPlan` catalog       |
| `SubscriptionRequiredDirective` | Disables form controls when not Full access          |
| `subscription.utils.ts`         | Severity / label helpers for status & access display |

```html
<!-- Auto-disabled in ReadOnly / PaymentOnly -->
<button pButton label="{{ t('common.save') }}" appSubscriptionRequired (click)="save()"></button>
```

---

## Configuration Reference

`appsettings.json → Subscription` is bound to `SubscriptionOptions`:

```json
{
  "Subscription": {
    "GracePeriodDays": 7,
    "SuspensionPeriodDays": 30,
    "DefaultTrialDays": 30
  }
}
```

```csharp
public sealed class SubscriptionOptions
{
    public const string SectionName = "Subscription";

    [Range(1, 30)]  public required int GracePeriodDays      { get; init; }
    [Range(1, 60)]  public required int SuspensionPeriodDays { get; init; }
    [Range(1, 90)]  public required int DefaultTrialDays     { get; init; }
}
```

> Plan-specific limits are **NOT** in `appsettings`. They live on the `SubscriptionPlan` rows in the database, edited via the SuperAdmin platform UI at `/platform/subscription-plans`. What a tenant pays is in neither: it is on the tenant's periods.

---

## Related Docs

- [CACHE-SYSTEM.md](platform/CACHE-SYSTEM.md) — cache tags, invalidation patterns
- [CONCURRENT-SESSION-LIMIT.md](auth/CONCURRENT-SESSION-LIMIT.md) — single-active-session enforcement (relies on `SeatCount`)
- [IMPERSONATION.md](auth/IMPERSONATION.md) — SuperAdmin impersonation flow
- [PROJECT-PLAN-REFERENCE.md](PROJECT-PLAN-REFERENCE.md) — system reference index
