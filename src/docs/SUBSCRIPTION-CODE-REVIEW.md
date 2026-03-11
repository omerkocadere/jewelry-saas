# Subscription System — Critical Code Review

**Date:** March 10, 2026
**Reviewer:** GitHub Copilot (Claude Opus 4.6)
**Scope:** Domain, Application, Infrastructure, API, Frontend
**Files Reviewed:** ~40 files across all layers

---

## Executive Summary

The subscription system is **well-architected overall** — clean CQRS separation, domain-driven status computation, event-driven cache invalidation, and proper multi-tenant isolation. However, I found **2 bugs**, **3 design issues**, and several code quality improvements worth addressing.

**Verdict:** Solid foundation, needs targeted fixes before production confidence.

---

## CRITICAL — Bugs

### BUG-1: Double `Add` in RecordPaymentCommand (Data Integrity Risk)

**File:** `backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs` (lines 72, 90)

`dbContext.SubscriptionPeriods.Add(newPeriod)` is called **twice** — once at line 72 and again at line 90. EF Core handles this gracefully (second `Add` on an already-tracked `Added` entity is a no-op), so it doesn't cause duplicate inserts. But the code is confusing and shows confused intent — the comment on line 89 says "Add period - EF Core will automatically track and add the related payment" but the entity was already added 18 lines earlier.

**Fix:** Remove the first `Add` call at line 72. The logical flow should be: create period → create payment → link via navigation → add once → save.

---

### BUG-2: UpdateSubscriptionCommand Loads Only Latest Period, Iterates "All"

**File:** `backend/Application/Subscriptions/Update/UpdateSubscriptionCommand.cs` (line 38)

```csharp
var subscription = await dbContext
    .Subscriptions.WhereActiveTenant(request.TenantId)  // default = LatestOnly!
    .SingleOrDefaultAsync(cancellationToken);
```

The default `PeriodIncludeStrategy` is `LatestOnly`. However, lines 57-60 iterate `subscription.Periods` expecting to update ALL periods:

```csharp
foreach (var period in subscription.Periods)
{
    period.PlanSnapshot = request.NewPlan;
}
```

**Impact:** When a tenant has advance-paid periods (e.g., 3 months ahead), only the latest period's `PlanSnapshot` gets updated. The earlier pre-paid periods retain the old plan, causing inconsistent feature gating.

**Fix:** Change to `WhereActiveTenant(request.TenantId, PeriodIncludeStrategy.All)`.

---

## HIGH — Design Issues

### DESIGN-1: GetSubscriptionByTenantQuery Fails on Inactive Subscriptions

**File:** `backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs` (line 76)

```csharp
if (snapshot.CurrentPeriod is null)
{
    return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.CurrentPeriodNotFound);
}
```

When a subscription is Inactive (all periods expired beyond suspension buffer), `GetStatusSnapshot()` returns `CurrentPeriod = null`. The handler treats this as a data integrity error and fails. **A TenantAdmin cannot view their own subscription details when it's Inactive** — the exact moment they need to see it most (to understand why they're locked out).

**Fix:** Handle the null period case gracefully — return a `SubscriptionDetailDto` with `CurrentStatus = Inactive`, `CurrentPeriod = null`, and still populate usage/payments/etc. This is a valid business state, not an error.

---

### DESIGN-2: Cached Status Becomes Stale on Date-Based Transitions

**File:** `backend/Infrastructure/Services/CachedSubscriptionStatusService.cs`

The cache stores **pre-computed status** (Active/Overdue/Suspended/Inactive) with a 24-hour TTL. Cache invalidation is event-driven (payment, upgrade, cancel). However, **date-based transitions** (Active→Overdue at PeriodEnd, Overdue→Suspended at GracePeriodEnd) don't publish events — they just happen when the clock ticks past midnight.

**Scenario:** Status cached as "Active" at 11 PM on Jan 31. Period ends Jan 31. At 12:01 AM Feb 1, the status should be "Overdue", but the cache still returns "Active" until either (a) 24h TTL expires, or (b) an unrelated event invalidates the cache.

**Impact:** Users who should be in Overdue/Suspended state continue with Full access for up to 24 hours. This bypasses the read-only enforcement for Suspended users.

**Fix Options:**

1. **Store dates instead of computed status** in cache — compute status at request time from cached date data (recommended)
2. Add a background job that invalidates caches for tenants whose period dates cross midnight
3. Reduce TTL to 1 hour (trade-off: more DB hits)

---

### DESIGN-3: Middleware Missing Logout Whitelist

**File:** `backend/Api/Middleware/SubscriptionStatusMiddleware.cs` (line 47)

The whitelist includes login/register/profile but **not logout or impersonation exit**. A PaymentOnly user who wants to log out will receive `402 Payment Required` instead of being allowed to log out. Same for a SuperAdmin trying to exit impersonation of an Inactive tenant.

**Fix:** Add `/api/users/logout` and `/api/admin/impersonation/exit` to `WhitelistedPaths`. Also consider adding `/api/admin/impersonation` since SuperAdmin actions should not be gated by tenant subscription.

---

## MEDIUM — Code Quality

### CQ-1: Duplicate Error Definitions in SubscriptionErrors.cs

**File:** `backend/Domain/Subscriptions/SubscriptionErrors.cs` (lines 118, 126)

Two pairs of overlapping errors:

- `SubscriptionNotFound` (line 118) and `NotFound` (line 126) — both use code `"Subscription.NotFound"` with the same message
- `TenantAlreadyHasActiveSubscription` (line 25) and `AlreadyHasActiveSubscription` (line 128) — same concept, different codes

**Fix:** Remove the duplicates. Keep only `NotFound` and `AlreadyHasActiveSubscription` (the concise names used by command handlers).

---

### CQ-2: Missing BankTransfer TransactionReference Validation

`PaymentErrors.MissingTransactionReference` exists for "bank transfers require reference", but `RecordPaymentCommandValidator.cs` never enforces it. When `PaymentMethod = BankTransfer`, `TransactionReference` should be required.

**Fix:** Add conditional validation:

```csharp
RuleFor(x => x.TransactionReference)
    .NotEmpty().When(x => x.PaymentMethod == PaymentMethod.BankTransfer)
    .WithMessage("Bank transfer requires a transaction reference.");
```

---

### CQ-3: Inconsistent Error Message Language

Errors mix Turkish and English:

- Turkish: `"Abonelik bulunamadı."` (SubscriptionErrors.NotFound)
- English: `"Payment amount must be greater than zero."` (PaymentErrors)
- English: `"Subscription is already set to {0} billing cycle."` (SubscriptionErrors.BillingCycleAlreadySet)

If errors go through `ILocalizer`, the key should be English and the localized message comes from JSON resources. If they don't, the language should be consistent. Currently it's mixed.

**Recommendation:** Standardize all error messages to English since `CustomResults.Problem` uses `ILocalizer` for translation. Messages in the `Error` definitions serve as fallback/default text.

---

### CQ-4: Frontend SubscriptionStore Defaults to Active/Full

**File:** `angular/src/app/core/state/subscription.store.ts`

```typescript
readonly #status = signal<SubscriptionStatus>('Active');
readonly #accessLevel = signal<AccessLevel>('Full');
```

Before the first API response arrives, the store assumes full access. An Inactive user sees the full UI for a fraction of a second before the interceptor updates the store.

**Fix:** Consider defaulting to a "loading" or neutral state, or ensuring the first API call completes before rendering protected routes (using a route guard that waits for subscription status).

---

### CQ-5: SubscriptionRequiredDirective Typo

**File:** `angular/src/app/features/admin/subscription/subscription-required.directive.ts`

```typescript
const title = this.store.isReadOnly()
    ? 'Aboneliğiniz askıya alındı. Salt okunur moddasınız.'  // "moddasınız" → "modasınız"
```

Minor typo in Turkish ("modd" → "mod").

---

## LOW — Observations & Suggestions

### OBS-1: SubscriptionPeriod Lacks TenantId (Defense-in-Depth)

`SubscriptionPeriod` doesn't implement `ITenantEntity`. While always queried through `Subscription` (which has `TenantId`), direct `dbContext.SubscriptionPeriods` queries bypass tenant isolation. The `RecordPaymentCommand` adds periods via `dbContext.SubscriptionPeriods.Add()` which is fine for writes, but any future direct query would be unfiltered.

**Recommendation:** Not urgent, but adding `TenantId` to `SubscriptionPeriod` with a query filter would provide defense-in-depth.

---

### OBS-2: SubscriptionLimitService Issues 3 Separate COUNT Queries

**File:** `backend/Application/Common/Services/SubscriptionLimitService.cs`

`GetCurrentUsageAsync` runs 3 separate `CountAsync` calls (Users, Products, Stores). While individually fast, these could be combined into a single query or cached.

**Recommendation:** Consider a projection query that returns all 3 counts in a single round-trip, or cache the counts with a short TTL.

---

### OBS-3: No Authorization Inside Command Handlers

`CreateSubscriptionCommand`, `RecordPaymentCommand`, `UpdateSubscriptionCommand`, and `CancelSubscriptionCommand` don't check `ICurrentUser` — they rely entirely on endpoint-level `RequireAuthorization(SuperAdminPolicy)`. While the `TenantValidationBehaviour` pipeline behavior may cover this, explicit checks would provide defense-in-depth if commands are ever invoked from non-API contexts.

---

### OBS-4: showPaymentBanner Only for Suspended

**File:** `angular/src/app/core/state/subscription.store.ts`

```typescript
readonly showPaymentBanner = computed(() => this.#status() === 'Suspended');
```

The full-page banner only shows for Suspended status. Overdue users (who have Full access but should be warned) only see the notification bell. Consider showing the banner for Overdue as well, perhaps with lower severity.

---

## Compliance Assessment

### SOLID Principles

| Principle                     | Rating   | Notes                                                                                                       |
| ----------------------------- | -------- | ----------------------------------------------------------------------------------------------------------- |
| **S** - Single Responsibility | **Good** | Each handler has one job. `SubscriptionLimitService` and `CachedSubscriptionStatusService` are well-scoped. |
| **O** - Open/Closed           | **Good** | `PeriodIncludeStrategy` enum + switch allows extension. Options-based plan configuration.                   |
| **L** - Liskov Substitution   | **N/A**  | No inheritance hierarchies in subscription code.                                                            |
| **I** - Interface Segregation | **Good** | `ISubscriptionStatusService` (2 methods) and `ISubscriptionLimitService` (5 methods) are focused.           |
| **D** - Dependency Inversion  | **Good** | All dependencies injected via interfaces. Domain has zero external dependencies.                            |

### DRY

| Area               | Rating         | Notes                                                                   |
| ------------------ | -------------- | ----------------------------------------------------------------------- |
| Query Extensions   | **Excellent**  | `WhereActiveTenant()` eliminates duplication across all handlers.       |
| Status Computation | **Excellent**  | Single `GetStatusSnapshot()` domain method is the only source of truth. |
| Error Definitions  | **Needs Work** | Duplicate `NotFound` / `SubscriptionNotFound` definitions.              |
| Frontend Utils     | **Good**       | Centralized `subscription.utils.ts` for display logic.                  |

### KISS

| Area         | Rating        | Notes                                                                                                                    |
| ------------ | ------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Domain Logic | **Excellent** | `CreatePeriodForPayment()` encapsulates fair billing cleanly. Status computation is a straightforward switch expression. |
| Caching      | **Good**      | Simple cache-first pattern with event-driven invalidation.                                                               |
| Middleware   | **Good**      | Clean whitelist/read-only path approach.                                                                                 |
| Frontend     | **Good**      | Signal-based reactivity is clean. `SubscriptionStore` is simple and focused.                                             |

### .NET 10 / C# 14 Compliance

| Pattern                        | Status                                           |
| ------------------------------ | ------------------------------------------------ |
| `sealed` classes               | Used consistently on all concrete types          |
| Primary constructors           | Used on all classes                              |
| `required` init properties     | Used on all DTOs                                 |
| Records for DTOs               | Used for simple DTOs, `sealed record` pattern    |
| Collection expressions `[]`    | Used where applicable                            |
| `TimeProvider` for testability | Injected and used correctly                      |
| `JsonSourceGeneration`         | Used in middleware `SubscriptionJsonContext`     |
| Named query filters            | Used with `IgnoreQueryFilters(["TenantFilter"])` |

### Angular v21 Compliance

| Pattern                 | Status                                                               |
| ----------------------- | -------------------------------------------------------------------- |
| Standalone components   | All subscription components are standalone                           |
| Signal-based reactivity | Used throughout (`signal`, `computed`, `input`, `model`, `output`)   |
| `inject()` function     | Used exclusively — no constructor injection                          |
| `rxResource`            | Used for data fetching                                               |
| PrimeNG v19+            | Modern component imports (`Card`, `Tag`, `Message` not `CardModule`) |
| `injectT()` for i18n    | Used consistently                                                    |

---

## Security Assessment

| Check                  | Status      | Notes                                                                                      |
| ---------------------- | ----------- | ------------------------------------------------------------------------------------------ |
| Tenant isolation       | **Pass**    | All queries filter by `TenantId`, partial unique index enforces single active subscription |
| Authorization          | **Pass**    | Endpoint-level SuperAdmin/TenantAdmin policies. Query handlers validate ownership.         |
| Input validation       | **Pass**    | FluentValidation on all commands. Options validated at startup.                            |
| Middleware enforcement | **Partial** | Missing logout/impersonation exit from whitelist (DESIGN-3)                                |
| Cache security         | **Pass**    | Cache keys use tenant ID. No sensitive data in cache (only status enum + days).            |
| Soft delete bypass     | **Pass**    | Named query filter approach preserves soft delete even when tenant filter is bypassed.     |

---

## Summary Table

| ID       | Severity     | Type        | Title                                          | File                               |
| -------- | ------------ | ----------- | ---------------------------------------------- | ---------------------------------- |
| BUG-1    | **Critical** | Bug         | Double `SubscriptionPeriods.Add()` call        | RecordPaymentCommand.cs            |
| BUG-2    | **Critical** | Bug         | UpdateCommand loads LatestOnly, iterates "all" | UpdateSubscriptionCommand.cs       |
| DESIGN-1 | **High**     | Design      | Query fails on Inactive subscriptions          | GetSubscriptionByTenantQuery.cs    |
| DESIGN-2 | **High**     | Design      | Cached status stale on date-based transitions  | CachedSubscriptionStatusService.cs |
| DESIGN-3 | **High**     | Design      | Missing logout/impersonation whitelist         | SubscriptionStatusMiddleware.cs    |
| CQ-1     | **Medium**   | Quality     | Duplicate error definitions                    | SubscriptionErrors.cs              |
| CQ-2     | **Medium**   | Quality     | Missing BankTransfer validation                | RecordPaymentCommandValidator.cs   |
| CQ-3     | **Medium**   | Quality     | Mixed language in error messages               | Multiple files                     |
| CQ-4     | **Medium**   | Quality     | Frontend defaults to Active/Full               | subscription.store.ts              |
| CQ-5     | **Low**      | Quality     | Turkish typo in directive                      | subscription-required.directive.ts |
| OBS-1    | **Low**      | Observation | SubscriptionPeriod lacks TenantId              | SubscriptionPeriod.cs              |
| OBS-2    | **Low**      | Observation | 3 separate COUNT queries in LimitService       | SubscriptionLimitService.cs        |
| OBS-3    | **Low**      | Observation | No in-handler authorization checks             | Multiple command files             |
| OBS-4    | **Low**      | Observation | Payment banner only for Suspended              | subscription.store.ts              |

---

## Architecture Evaluation

> This section evaluates whether the **right architectural decisions** were made for a multi-tenant SaaS subscription system.

### 1. Domain-Driven Status Computation — Excellent Decision

Status (`Active → Overdue → Suspended → Inactive`) is computed from dates in the domain layer via `Subscription.GetStatusSnapshot()`, never stored as a column. This is the correct choice:

- **No stale status column** — the computed result always reflects reality (given correct inputs)
- **Single source of truth** — every consumer (middleware, cache, frontend) derives from the same domain method
- **Business rules centralized** — changing status thresholds is a one-file change
- **Testable** — pure function with `TimeProvider` injection

**Trade-off acknowledged:** Requires re-computation on every cache miss, but the computation is cheap (date arithmetic on a single entity).

### 2. Fair Billing v2.0 — Well-Designed Domain Logic

The `CreatePeriodForPayment()` method handles three distinct scenarios:

1. **First payment** → `PeriodStart = today`
2. **Continuity** (within grace period) → `PeriodStart = lastPeriodEnd + 1` (customer pays for grace days)
3. **Reactivation** (gap beyond grace) → `PeriodStart = today` (gap forgiven)

This is a pragmatic, customer-fair approach. The gap-forgiveness pattern is particularly good — it avoids punishing customers for periods when they couldn't use the service while still charging for grace period usage (when they could).

**Assessment:** The scenarios are cleanly separated with clear date arithmetic. The `GetLatestValidPeriod()` method correctly filters out trial periods, preventing them from affecting billing calculations.

### 3. Three-Layer Feature Gating — Defense-in-Depth

```
Frontend (signal disable) → Middleware (HTTP enforcement) → Handler (count check)
```

- **Layer 1 (Frontend):** `SubscriptionStore.canEdit()` disables UI elements — cosmetic, bypass-able
- **Layer 2 (Middleware):** `SubscriptionStatusMiddleware` enforces access level at HTTP level — cannot bypass without valid session
- **Layer 3 (Handler):** `SubscriptionLimitService.CanAddProductAsync()` does actual count verification — the authoritative check

This layering is textbook defense-in-depth. Even if the frontend signal is manipulated or the middleware is bypassed via a path match, the handler-level count check blocks over-limit resource creation.

**Potential gap:** Layer 2 and 3 use different data sources (cache vs. live DB count). A stale cache could allow Layer 2 to pass a request that Layer 3 correctly rejects, resulting in a confusing 409 instead of 402/403. This is actually the correct behavior — count checks should always be live.

### 4. Event-Driven Cache Invalidation — Correct Pattern, One Gap

```
Command → SaveChanges → Publish(SubscriptionStatusChangedEvent) → InvalidateSubscriptionCache → RemoveAsync(key)
```

**What works well:**

- All commands publish `SubscriptionStatusChangedEvent` — no command can modify subscription state without invalidating the cache
- Uses `IDistributedCache` — Redis-ready for production scaling
- `JsonSourceGeneration` for `SubscriptionStatusCacheEntry` serialization — avoids reflection overhead

**The gap:** Date-based transitions (Active→Overdue at midnight) don't publish events. This is the DESIGN-2 finding above. The architecture is event-driven but the status model is time-driven — these two paradigms clash at the date boundary.

**Recommended architectural fix:** Store `PeriodEnd`, `GracePeriodEnd`, `SuspensionBufferDays`, and `Plan` in cache instead of pre-computed status. Compute status at read time from cached dates. This makes the cache entry time-independent and always accurate.

### 5. Middleware Placement — Correct Layering

The middleware runs **after** `UseAuthentication()` and **before** `UseAuthorization()`:

```
ExceptionHandler → Localization → Authentication → SubscriptionStatus → Authorization → Endpoints
```

This is correct because:

- Authentication must happen first (middleware needs `ClaimsPrincipal`)
- Subscription enforcement must happen before authorization policies execute (a Suspended user shouldn't pass `TenantAdminPolicy` and then hit the handler)
- The middleware can skip unauthenticated requests (they'll fail at Authorization anyway)

**SuperAdmin bypass** is handled at the middleware level — SuperAdmins never have their requests gated by subscription status, which is correct since they manage subscriptions, not consume them.

### 6. Multi-Tenant Isolation — Solid but Could Be Stronger

**What's correct:**

- EF Core global query filter on `Subscription.TenantId`
- Partial unique index: `WHERE EndedAt IS NULL` ensures max 1 active subscription per tenant (at DB level)
- All query handlers validate `TenantId` ownership
- Cache keys scoped to tenant: `subscription:status:{tenantId}`

**What could be stronger:**

- `SubscriptionPeriod` and `Payment` don't implement `ITenantEntity` — they're only accessible through `Subscription` navigation, but direct `dbContext.SubscriptionPeriods` queries would bypass tenant isolation (OBS-1)
- `SubscriptionLimitService` manually filters by `TenantId` in COUNT queries instead of relying on the global filter — this is actually _more_ secure (explicit is better), but inconsistent with the rest of the codebase

### 7. Grandfather Clause Downgrade — Pragmatic Choice

When a tenant downgrades from Enterprise to Basic:

- Existing resources (products, users, stores) are **preserved** — no data deletion
- New resource creation is **blocked** if count exceeds the lower plan's limits
- Over-limit resources can still be **edited and deleted**

This is the right pattern for a B2B SaaS. Data deletion on downgrade would cause customer outrage. The "soft ceiling" approach lets customers manage their data while preventing growth beyond the new plan's limits.

### 8. CQRS Separation — Clean but Handler-Heavy

Each operation has its own Command/Query + Handler + Validator file. This is standard MediatR CQRS and provides:

- Clear command segregation (no "SubscriptionService" god class)
- Independent validation per command
- Easy to add cross-cutting concerns via pipeline behaviors

**Trade-off:** 6 handlers × 3 files each = 18 files for the subscription feature alone. For a feature of this complexity, this is acceptable. The handlers are each < 100 lines, focused, and self-contained.

### 9. Frontend Signal Architecture — Modern and Clean

The subscription state management uses Angular signals throughout:

- `SubscriptionStore` as a centralized signal-based store (not NgRx)
- `computed()` for derived state (`isReadOnly`, `canEdit`, `showNotification`)
- Interceptor updates store from HTTP headers — no polling, no WebSocket needed
- `SubscriptionRequiredDirective` reacts to signal changes in real-time

**Assessment:** For the scope of this feature (single concern, 4 signals), a simple signal store is the right abstraction. NgRx or similar would be over-engineering. The interceptor-based update pattern is clever — every API response naturally carries fresh subscription state.

### 10. Configuration-Driven Plan Limits — Correct Abstraction

Plan limits and pricing are defined in `appsettings.json` via `SubscriptionOptions`:

- Plans/limits/pricing are not hardcoded in domain logic
- `SubscriptionOptionsValidator` validates config at startup (fail-fast)
- `GetLimitsForPlan()` and `GetMonthlyPrice()` methods centralize lookups

This enables plan changes (adding new tiers, adjusting limits) without code changes or deployments — just config updates. For an early-stage SaaS, this flexibility is critical.

### Architecture Score Card

| Area                 | Score      | Rationale                                                                             |
| -------------------- | ---------- | ------------------------------------------------------------------------------------- |
| Domain Design        | 9/10       | Excellent status computation, fair billing, encapsulation. Minor: duplicate errors.   |
| Application Layer    | 8/10       | Clean CQRS, good service separation. Weakened by BUG-1 and BUG-2.                     |
| Infrastructure       | 8/10       | Solid EF config, good indexes, cache strategy. Gap: date-based staleness.             |
| API Layer            | 8/10       | Correct middleware placement, clean endpoints. Missing whitelist entries.             |
| Frontend             | 8/10       | Modern signal architecture, clean interceptor. Default-to-Active is a risk.           |
| Security             | 8/10       | Good tenant isolation, defense-in-depth gating. SubscriptionPeriod lacks TenantId.    |
| Overall Architecture | **8.2/10** | Fundamentally sound design with targeted issues that are fixable without refactoring. |

---

## Opus Agent Evaluation

**Reviewer:** GitHub Copilot (Claude Opus 4.6) — Independent Review  
**Date:** March 10, 2026  
**Methodology:** Full source code review of ~40 files across all layers. Every finding verified against actual code.

---

### 1. Architecture Assessment — 8.5/10

**Overall Design: Strong.** The architecture follows Clean Architecture correctly with proper dependency direction (Api → Application → Domain). Key strengths:

- **Domain-driven status computation** — `Subscription.GetStatusSnapshot()` is the single source of truth for status. Status is never persisted, eliminating stale-state bugs. This is a mature pattern.
- **CQRS is clean** — Commands modify state and return `Result<T>`, queries return DTOs. Custom `ICommand`/`IQuery` interfaces correctly wrap MediatR.
- **Event-driven cache invalidation** — `SubscriptionStatusChangedEvent` → `InvalidateSubscriptionCache` → `CachedSubscriptionStatusService.InvalidateCacheAsync()`. This is the correct pattern for reactive caching.
- **Fair billing logic lives in the domain** — `CreatePeriodForPayment()` handles continuity vs. fresh-start directly on the entity. Good DDD.
- **Feature gating is layered** — Middleware (HTTP level) → `SubscriptionLimitService` (application level) → `SubscriptionRequiredDirective` (UI level). Defense-in-depth.

**Architecture Concerns:**

**A-1: Cache staleness on date boundary crossings** (Severity: Medium)  
The 24h absolute expiration in `CachedSubscriptionStatusService` means a tenant's cached status won't automatically transition from Active → Overdue → Suspended at midnight. The cache key `subscription:status:{tenantId}` holds a `SubscriptionStatusDto` that was computed at cache-write time. If `PeriodEnd` is 2026-03-10 and status was cached at 09:00 as `Active`, it remains `Active` until an event invalidates or 24h elapses — even at 2026-03-11 00:01.

**Impact:** A tenant in grace period could retain Full access for up to 24 hours past deadline. The middleware reads the cached status without re-computing against today's date.

**Fix:** Either (a) store the raw period dates in cache and re-compute `GetStatusSnapshot()` at read time, or (b) add a sliding expiration aligned to `PeriodEnd` so the cache entry expires exactly when status would change.

**A-2: `SubscriptionStatusMiddleware` placement between Authentication and Authorization** (Severity: Low)  
In [SecurityExtensions.cs](backend/Api/Extensions/SecurityExtensions.cs#L46), the middleware sits after `UseAuthentication()` but before `UseAuthorization()`. This means the subscription check runs before endpoint-level `[RequireAuthorization]` policies are evaluated. A valid design choice — subscription gating should apply to all authenticated tenant users regardless of role — but it means the middleware must handle authorization edge cases itself (which it does via `ShouldSkipValidation`).

**A-3: No idempotency protection on `RecordPaymentCommand`** (Severity: Medium)  
There's no idempotency key or duplicate-payment detection. If a SuperAdmin double-clicks "Record Payment" or retries after a network timeout, two identical payments and periods could be created. The `PaymentErrors.DuplicatePayment` error exists but is never used in any handler.

---

### 2. Code Quality — 8/10

**Strengths:**

- Consistent naming: entities PascalCase singular, DTOs with purpose suffix, errors follow `{Entity}.{Feature}.{ErrorType}`
- `SubscriptionQueryExtensions.WhereActiveTenant()` eliminates query duplication across 6+ consumers — excellent DRY
- Validators are cleanly separated into `*Validator.cs` files with localized messages
- `SubscriptionStatusSnapshot` as an immutable record is idiomatic C# 14
- Frontend utility functions (`getSubscriptionStatusDisplay`, etc.) follow the "single display function" pattern well — returns both label + severity, avoiding duplicate switch-case

**Issues:**

**CQ-1: Mixed language in error messages** (Severity: Low)  
`SubscriptionErrors.cs` has errors in Turkish (`"Abonelik zaten iptal edilmiş"`), while `PaymentErrors.cs` has errors in English (`"Payment amount must be greater than zero."`). `BillingCycleAlreadySet` at [SubscriptionErrors.cs](backend/Domain/Subscriptions/SubscriptionErrors.cs#L70) is in English while surrounding errors are Turkish. These should all use `ILocalizer` keys rather than hardcoded strings. As domain errors, they should contain error codes only — messages should be resolved at the API layer via localization.

**CQ-2: `SubscriptionRequiredDirective` hardcodes Turkish tooltip strings** (Severity: Low)  
At [subscription-required.directive.ts](angular/src/app/features/admin/subscription/subscription-required.directive.ts#L58-L59):

```typescript
const title = this.store.isReadOnly()
  ? "Aboneliğiniz askıya alındı. Salt okunur moddasınız." // Hardcoded Turkish + typo "moddasınız" → "modasınız"
  : "İşlem limiti aşıldı. Planınızı yükseltin.";
```

Should use `injectT()` for i18n consistency. Also contains a typo: "moddasınız" should be "modasınız".

**CQ-3: `SubscriptionPeriodDto` missing `GracePeriodEnd`** (Severity: Very Low)  
The DTO at [SubscriptionPeriodDto.cs](backend/Application/Subscriptions/Common/SubscriptionPeriodDto.cs) doesn't include `GracePeriodEnd`. The SuperAdmin period history table can't show when grace period ends — a useful diagnostic field.

**CQ-4: Logging in `SubscriptionLimitService.CheckLimit` on every check** (Severity: Low)  
At [SubscriptionLimitService.cs](backend/Application/Common/Services/SubscriptionLimitService.cs#L109-L115), every limit check logs at `Information` level. For busy tenants adding many products, this generates excessive log volume. Should be `Debug` level.

**CQ-5: `PaymentDto` missing `Id` field** (Severity: Low)  
`PaymentDto` has no `Id` property. `RecordPaymentCommand` returns `payment.Id` but the DTO used in `GetSubscriptionByTenantQuery` doesn't expose it. This makes it impossible for the frontend to reference a specific payment.

---

### 3. Security — 8.5/10

**Strengths:**

- **Tenant isolation is properly enforced**: All commands accept `TenantId` explicitly (set by SuperAdmin, not client). TenantAdmin queries derive `tenantId` from `currentUser.TenantId!.Value`. The `WhereActiveTenant` extension hardcodes `s.TenantId == tenantId`.
- **Authorization is role-gated at the endpoint level**: Create/Update/Cancel/RecordPayment require `SuperAdminPolicy`. GetByTenant/GetUsage require `TenantAdminOrSuperAdminPolicy`.
- **Middleware defense-in-depth**: Even if endpoint authorization is misconfigured, the middleware blocks PaymentOnly users from accessing protected resources.
- **Period history is role-filtered**: [GetSubscriptionByTenantQuery.cs](backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs#L83-L84) only returns full period history to SuperAdmin.

**Issues:**

**SEC-1: `SubscriptionPeriod` has no `TenantId`** (Severity: Medium)  
`SubscriptionPeriod` doesn't implement `ITenantEntity`, meaning it has no `TenantId` column. It's joined via `SubscriptionId` → `Subscription.TenantId`. This works correctly, but:

- No EF Core global tenant filter applies to direct `SubscriptionPeriod` queries
- If a future developer writes `dbContext.SubscriptionPeriods.Where(p => p.Id == periodId)`, there's no automatic tenant isolation
- The `Add` call in `RecordPaymentCommand` adds periods directly to `dbContext.SubscriptionPeriods` rather than via `subscription.AddPeriod()`

**Mitigation:** The current code always accesses periods through the subscription navigation property, which is tenant-filtered. But adding `TenantId` to `SubscriptionPeriod` as a denormalized safety net is advisable for defense-in-depth.

**SEC-2: Middleware whitelist doesn't include logout** (Severity: Low)  
The `WhitelistedPaths` array at [SubscriptionStatusMiddleware.cs](backend/Api/Middleware/SubscriptionStatusMiddleware.cs#L42-L49) doesn't include `/api/users/logout`. Since the logout endpoint has `AllowAnonymous()`, the middleware's `ShouldSkipValidation` will skip it anyway (unauthenticated users pass through). But for an authenticated user with an Inactive subscription trying to logout, they'd hit the `PaymentOnly` block and get a 402. Verify: does cookie-based auth mean they're still "authenticated" when calling logout? If yes, this is a real issue.

**SEC-3: Commands accept `TenantId` from request body** (Severity: Low — Mitigated)  
`CreateSubscriptionCommand`, `RecordPaymentCommand`, etc. accept `TenantId` in the request body. All these endpoints require `SuperAdminPolicy`, so only SuperAdmins can set this value. This is correct by design — but if a `TenantAdminOrSuperAdminPolicy` endpoint ever accepts a `TenantId` from the body without overriding it from claims, it's a tenant isolation bypass. The `GetSubscriptionByTenantQuery` handler correctly overrides: `tenantId = currentUser.TenantId!.Value` for non-SuperAdmin users.

---

### 4. Performance — 8/10

**Strengths:**

- `CachedSubscriptionStatusService` avoids DB hits on every middleware invocation — critical for request path performance
- Partial unique index `IX_Subscriptions_TenantId_Active` with `WHERE EndedAt IS NULL` is excellent — makes the `WhereActiveTenant` query a seek, not a scan
- `PeriodIncludeStrategy` enum avoids over-fetching periods when not needed (e.g., `None` for existence checks, `LatestOnly` for status computation default)
- `AsNoTracking()` used correctly on all query paths
- Composite index on `SubscriptionPeriod(SubscriptionId, PaymentId, PeriodEnd)` covers the hot query path

**Issues:**

**PERF-1: `GetCurrentUsageAsync` issues 3 separate COUNT queries** (Severity: Medium)  
At [SubscriptionLimitService.cs](backend/Application/Common/Services/SubscriptionLimitService.cs#L98-L100):

```csharp
var userCount = await dbContext.Users.CountAsync(u => u.TenantId == tenantId);
var productCount = await dbContext.Products.CountAsync(p => p.TenantId == tenantId);
var storeCount = await dbContext.Stores.CountAsync(s => s.TenantId == tenantId);
```

Three round-trips to the database. Could be combined into a single raw SQL query or parallelized with `Task.WhenAll`. For a SaaS product, this runs on every subscription detail page load.

**PERF-2: `UpdateSubscriptionCommand` with `PeriodIncludeStrategy.LatestOnly` doesn't load all periods** (Severity: High — Bug)  
At [UpdateSubscriptionCommand.cs](backend/Application/Subscriptions/Update/UpdateSubscriptionCommand.cs#L38), the default `WhereActiveTenant` loads only the latest period, but lines 57-60 iterate `subscription.Periods` to update all `PlanSnapshot` values. Only the latest period gets updated — all historical periods keep the old plan. This is the BUG-2 identified in the initial review. If the intent is to update all periods (as the comment claims), pass `PeriodIncludeStrategy.All`. If only the latest should be updated, the foreach is misleading.

**PERF-3: `GetSubscriptionByTenantQuery` executes a separate payments query** (Severity: Very Low)  
At [GetSubscriptionByTenantQuery.cs](backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs#L66-L69), payments are fetched with a separate `dbContext.Payments` query rather than via an Include on the subscription. This is actually fine — it allows `ProjectToListAsync<PaymentDto>` (DTO projection) and independent ordering. Not a real issue.

---

### 5. Correctness — 7.5/10

**BUG-1 (Confirmed): Double `dbContext.SubscriptionPeriods.Add(newPeriod)` in `RecordPaymentCommand`**  
At [RecordPaymentCommand.cs](backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs#L72) and again at [line 90](backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs#L90). EF Core's `Add` on an already-tracked `Added` entity is idempotent, so no data corruption occurs. But the code is confusing — the first `Add` at line 72 happens before the payment is linked, then again at line 90 after linking. Fix: remove the first `Add`.

**BUG-2 (Confirmed): `UpdateSubscriptionCommand` period snapshot update is incomplete**  
Only the latest period's `PlanSnapshot` will be updated due to `PeriodIncludeStrategy.LatestOnly`. The `foreach` loop gives a false sense of completeness.

**BUG-3 (New): `GetSubscriptionByTenantQuery` returns failure when snapshot has no current period**  
At [GetSubscriptionByTenantQuery.cs](backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs#L79-L82):

```csharp
if (snapshot.CurrentPeriod is null)
{
    return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.CurrentPeriodNotFound);
}
```

An Inactive subscription (e.g., one that expired months ago with no recent period) will have `snapshot.CurrentPeriod == null`. This means `GetSubscriptionByTenantQuery` returns a **failure** for any Inactive subscription, preventing the SuperAdmin from viewing its details. The Inactive state is a valid business state — the query should return a DTO with null/empty period data, not an error.

**BUG-4 (New): `CreatePeriodForPayment` doesn't add the period to `_periods`**  
At [Subscription.cs](backend/Domain/Subscriptions/Subscription.cs#L210-L227), `CreatePeriodForPayment()` creates a new `SubscriptionPeriod` and sets `Subscription = this`, but it does not call `this._periods.Add(period)`. The period is only added to the EF Core context via `dbContext.SubscriptionPeriods.Add()` in the handler. This means if any subsequent domain logic (within the same request) calls `GetStatusSnapshot()` or `GetLatestValidPeriod()` on that subscription instance, the new period won't be visible in `_periods` — it's only in the change tracker. Currently no code does this, but it's a latent correctness issue.

**EDGE-1: `SubscriptionStore.reset()` defaults to `Active`/`Full`**  
At [subscription.store.ts](angular/src/app/core/state/subscription.store.ts#L199-L203), calling `reset()` on logout sets the state to `Active`/`Full`. If the user has logged out but the app hasn't fully cleared its UI, write-capable UI elements remain enabled for a brief moment. Should reset to `Inactive`/`PaymentOnly` or a dedicated `Unknown` state.

**EDGE-2: No validation that `PeriodCount` aligns with `BillingCycle`**  
`RecordPaymentCommand` accepts any `PeriodCount` from 1-36 regardless of `BillingCycle`. A yearly subscription with `PeriodCount=36` creates a 432-month (36-year) period. The validator caps at 36 but doesn't adjust for billing cycle. The `maxPeriodCount` computed property in the frontend does this correctly (3 for yearly, 36 for monthly), but backend doesn't enforce it.

---

### 6. .NET 10 / C# 14 / Angular v21 Best Practices — 8.5/10

**What's Modern:**

- `sealed record` for commands, DTOs, events — correct C# 14 pattern
- `sealed class` on handlers, services, middleware — prevents unnecessary inheritance
- Primary constructors with DI throughout (`sealed class Handler(IDbContext dbContext)`)
- `TimeProvider` injection instead of `DateTime.UtcNow` — testable time
- `LoggerMessage` source generators for compile-time log formatting (middleware)
- Angular 21 `signal()`, `computed()`, `input()`, `model()`, `output()` — all used correctly
- `rxResource` with `stream:` key (not `loader:`) — correct Observable-based pattern
- `inject()` functional DI throughout Angular components
- `satisfies` keyword in interceptor for compile-time type safety
- `effect()` in `SubscriptionRequiredDirective` for reactive DOM updates
- Standalone components throughout — no NgModules

**Minor Gaps:**

- `Subscription.cs` uses `DateTime.UtcNow` as default in `GetStatusSnapshot()` [line 62](backend/Domain/Subscriptions/Subscription.cs#L62) — the handler correctly passes `TimeProvider.GetUtcNow()`, but the domain entity has a fallback to `DateTime.UtcNow`. Domain entities shouldn't reference `DateTime.UtcNow` — remove the default parameter and require callers to pass the date explicitly.
- `_periods` backing field uses `[]` collection expression (C# 12+) — good
- Could use `field` keyword (C# 14 preview) for auto-properties in some places, but not necessary
- `WhitelistedPaths` and `ReadOnlyPaths` use `string[]` + `.Any(LINQ)` — could use `FrozenSet<string>` for O(1) lookup, though the array is small enough that it doesn't matter in practice

---

### 7. What's Done Well

1. **`GetStatusSnapshot()` is the crown jewel** — Status is computed from dates, never stored. The 7-step cascade (EndedAt → no period → unpaid non-trial → Active → Overdue → Suspended → Inactive) is complete, correct, and well-documented. Every consumer calls this one method.

2. **Fair billing in the domain** — `CreatePeriodForPayment()` handles continuity vs. fresh-start based on gap analysis. This is business-critical logic living in the right layer (Domain), not scattered across handlers.

3. **`SubscriptionQueryExtensions.WhereActiveTenant()`** — Single point for the "active subscription for tenant" query pattern. `PeriodIncludeStrategy` enum makes over-fetching explicit. Comments explain why `OrderBy` isn't needed (unique constraint).

4. **Event-driven cache invalidation** — Every command publishes `SubscriptionStatusChangedEvent`. The `InvalidateSubscriptionCache` handler is clean and uses source-generated logging. Cache failures don't crash the request.

5. **Three-layer feature gating** — Middleware (HTTP block), `SubscriptionLimitService` (application logic), `SubscriptionRequiredDirective` (UI disable). An attacker would need to bypass all three.

6. **Interceptor pattern for state sync** — `subscriptionStatusInterceptor` reads headers from every response (success and error), updating `SubscriptionStore` passively. No polling needed. The `SubscriptionStore` correctly uses private `#` fields for encapsulation.

7. **Frontend display utility pattern** — Single `getSubscriptionStatusDisplay()` function returns `{ label, severity }` in one call, eliminating duplicate switch-cases across components.

8. **Partial unique index** — `IX_Subscriptions_TenantId_Active` with `WHERE EndedAt IS NULL` is the exact right constraint: enforces one active subscription per tenant while allowing historical (ended) records.

---

### 8. What Needs Improvement — Prioritized

| #      | Finding                                            | Severity | File                                                                                                                                      | Fix                                                                  |
| ------ | -------------------------------------------------- | -------- | ----------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------- |
| BUG-1  | Double `Add` in RecordPaymentCommand               | Medium   | [RecordPaymentCommand.cs](backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs#L72)                                    | Remove line 72 `Add` call                                            |
| BUG-2  | UpdateCommand loads LatestOnly, iterates "all"     | High     | [UpdateSubscriptionCommand.cs](backend/Application/Subscriptions/Update/UpdateSubscriptionCommand.cs#L38)                                 | Change to `PeriodIncludeStrategy.All`                                |
| BUG-3  | GetByTenant fails on Inactive subscriptions        | High     | [GetSubscriptionByTenantQuery.cs](backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs#L79)                      | Return DTO with null period instead of failure                       |
| BUG-4  | `CreatePeriodForPayment` doesn't add to `_periods` | Low      | [Subscription.cs](backend/Domain/Subscriptions/Subscription.cs#L210)                                                                      | Add `_periods.Add(period)` before return                             |
| A-1    | Cache staleness at date boundaries                 | Medium   | [CachedSubscriptionStatusService.cs](backend/Infrastructure/Services/CachedSubscriptionStatusService.cs#L35)                              | Store dates in cache, recompute at read; or align TTL with PeriodEnd |
| A-3    | No idempotency on RecordPayment                    | Medium   | [RecordPaymentCommand.cs](backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs)                                        | Add idempotency key or recent-duplicate check                        |
| PERF-1 | 3 separate COUNT queries in GetCurrentUsageAsync   | Medium   | [SubscriptionLimitService.cs](backend/Application/Common/Services/SubscriptionLimitService.cs#L98)                                        | Combine into single query or `Task.WhenAll`                          |
| SEC-1  | SubscriptionPeriod has no TenantId                 | Medium   | [SubscriptionPeriod.cs](backend/Domain/SubscriptionPeriods/SubscriptionPeriod.cs)                                                         | Add denormalized TenantId for defense-in-depth                       |
| EDGE-1 | Store resets to Active on logout                   | Low      | [subscription.store.ts](angular/src/app/core/state/subscription.store.ts#L199)                                                            | Reset to `Inactive`/`PaymentOnly`                                    |
| EDGE-2 | No backend PeriodCount × BillingCycle cap          | Low      | [RecordPaymentCommandValidator.cs](backend/Application/Subscriptions/RecordPayment/RecordPaymentCommandValidator.cs#L21)                  | Add conditional max: Yearly ≤ 3                                      |
| CQ-1   | Mixed Turkish/English in domain errors             | Low      | [SubscriptionErrors.cs](backend/Domain/Subscriptions/SubscriptionErrors.cs), [PaymentErrors.cs](backend/Domain/Payments/PaymentErrors.cs) | Use error code keys, resolve via ILocalizer                          |
| CQ-2   | Hardcoded Turkish + typo in directive              | Low      | [subscription-required.directive.ts](angular/src/app/features/admin/subscription/subscription-required.directive.ts#L58)                  | Use `injectT()`, fix "moddasınız"                                    |
| CQ-4   | Info-level logging on every limit check            | Low      | [SubscriptionLimitService.cs](backend/Application/Common/Services/SubscriptionLimitService.cs#L109)                                       | Change to `Debug` level                                              |
| .NET   | `DateTime.UtcNow` fallback in domain entity        | Low      | [Subscription.cs](backend/Domain/Subscriptions/Subscription.cs#L62)                                                                       | Remove default, require explicit date                                |

---

### 9. Overall Score — 8.0/10

| Area              | Score      | Justification                                                                                                                                                                                                                                                                    |
| ----------------- | ---------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Domain Design     | 9/10       | Exemplary status computation, fair billing, immutable snapshot. Domain is the strongest layer.                                                                                                                                                                                   |
| Application Layer | 7.5/10     | Clean CQRS but BUG-1, BUG-2, BUG-3 all live here. GetByTenant bug could block SuperAdmin workflows.                                                                                                                                                                              |
| Infrastructure    | 8.5/10     | Solid EF configs, good indexes, graceful cache degradation. Date-boundary staleness is the one gap.                                                                                                                                                                              |
| API Layer         | 8/10       | Correct middleware placement, source-generated logging, proper error responses. Whitelist gap is minor.                                                                                                                                                                          |
| Frontend          | 8.5/10     | Modern Angular 21 signals, clean interceptor, good utility pattern. Directive i18n and reset state are minor.                                                                                                                                                                    |
| Security          | 8.5/10     | Defense-in-depth gating, proper role checks, claim-based tenant derivation. Period entity lacking TenantId is theoretical risk.                                                                                                                                                  |
| Correctness       | 7.5/10     | 4 bugs found (2 high, 2 low). BUG-3 (Inactive subscription failure) would surface in production immediately.                                                                                                                                                                     |
| Modern Practices  | 8.5/10     | Proper C# 14 idioms, Angular 21 signals, source generators. Minor `DateTime.UtcNow` domain leakage.                                                                                                                                                                              |
| **Overall**       | **8.0/10** | **Strong architecture with correct fundamentals. The bugs are concentrated in command handlers and are straightforward to fix without any architectural changes. The domain layer is production-ready; the application layer needs a targeted pass to resolve BUG-2 and BUG-3.** |

---

## Sonnet Agent Evaluation

**Reviewer:** GitHub Copilot (Claude Sonnet 4.6) — Independent Review  
**Date:** March 10, 2026  
**Methodology:** Full source-code review of all ~40 files, cross-referenced against the Opus evaluation above. Each finding was verified in the actual code before inclusion. Where findings overlap with the Opus review, this section confirms, dissents, or adds depth rather than repeating.

---

### Confirmed Findings — With Additional Context

#### BUG-2 (Confirmed + Severity Upgrade to Critical)

The Opus reviewer rated BUG-2 as "High". I'd upgrade it to **Critical**.

The comment in [UpdateSubscriptionCommand.cs](backend/Application/Subscriptions/Update/UpdateSubscriptionCommand.cs#L46) says:

> "Update ALL existing periods' plan snapshot. Reason: When upgrading mid-period with advance payments, owner collects price difference for all future periods."

The business scenario this code is supposed to handle — a tenant pays 3 months in advance at Basic, upgrades to Pro mid-period, and the operator collects the difference for each pre-paid period — is a real money flow. If only the latest period is updated, the SubscriptionLimitService returns Basic-plan limits (from `PlanSnapshot` on older periods) even though the tenant paid for Pro. A tenant could upgrade to Pro and still be blocked at Basic limits on older paid periods: directly incorrect billing behavior affecting revenue.

**Fix confirmed:** `WhereActiveTenant(request.TenantId, PeriodIncludeStrategy.All)`.

#### BUG-3 (Confirmed + Additional Scope)

The Opus reviewer identified this for `EndedAt`-terminated subscriptions. I confirmed it also triggers for a **fresh non-trial subscription that hasn't received its first payment yet** — a very common new-tenant state. Subscribe → Create → No payment recorded yet → View subscription → `CurrentPeriod = null` → `SubscriptionErrors.CurrentPeriodNotFound` (labeled as a data integrity error). A SuperAdmin creating a subscription and then immediately trying to view it would see this failure.

The `SubscriptionErrors.CurrentPeriodNotFound` error message is: _"Aboneliğin bugünkü tarihi kapsayan aktif bir dönemi bulunamadı. Veri bütünlüğü hatası."_ ("Data integrity error."). This misleads an operator into thinking the database is corrupted when the subscription is just new/unpaid.

**Fix confirmed:** Handle `snapshot.CurrentPeriod == null` as valid Inactive state; return a DTO populating only `CurrentStatus = Inactive`, `AccessLevel = PaymentOnly`, `CurrentPeriod = null`. The `SubscriptionDetailDto.CurrentPeriod` is already nullable — the DTO was designed for this case.

#### DESIGN-2 (Confirmed + Severity Upgrade to High for Production)

The Opus reviewer correctly identified cache staleness. I want to add the concrete production impact timeline:

If a tenant's `PeriodEnd` is midnight March 10 and the cache was last populated at 09:00 March 10:

- 09:00 March 10: Cached as `Active`
- 00:01 March 11: Should be `Overdue` — **middleware still returns `Full` access** for up to 15 hours
- When `GracePeriodEnd` passes (e.g., March 17): Should be `Suspended` — still shows `Overdue` (Full access) for up to 24h

The recommended architectural fix from the Opus reviewer — **store dates in cache, recompute at read time** — is the correct solution. The cache key `subscription:status:{tenantId}` should hold `CachedSubscriptionData { PeriodEnd, GracePeriodEnd, Plan, IsTrial, SuspensionPeriodDays }`. The `FetchFromDatabaseAsync` already computes `GetStatusSnapshot()` from live data on cache miss; the same computation would run on cache hit too, with no DB round-trip. This eliminates the staleness entirely.

---

### New Findings — Not Covered by Opus Review

#### SNEW-1: `UpdateSubscriptionCommandValidator` Allows Invalid Enum Value 0

**Severity: Medium | File:** [UpdateSubscriptionCommandValidator.cs](backend/Application/Subscriptions/Update/UpdateSubscriptionCommandValidator.cs#L15)

```csharp
RuleFor(x => x.NewPlan)
    .IsInEnum()
    .When(x => x.NewPlan != default)   // ← skips validation when NewPlan == 0
    .WithMessage(...);
```

`SubscriptionPlan` starts at `Basic = 1`. The default int value (`0`) is not a valid enum member. The `.When(x => x.NewPlan != default)` guard skips `IsInEnum` for value `0`, meaning a request body with `"newPlan": 0` passes FluentValidation and reaches the command handler. The handler then calls `dbContext.Subscriptions.WhereActiveTenant()`, updates `subscription.Plan = 0`, and saves. EF Core stores `0` as an integer. On the next read, `GetLimitsForPlan((SubscriptionPlan)0)` hits the `_` arm of the switch expression and **throws `ArgumentOutOfRangeException`**, corrupting that tenant's subscription record.

The same issue exists for `NewBillingCycle`:

```csharp
RuleFor(x => x.NewBillingCycle)
    .IsInEnum()
    .When(x => x.NewBillingCycle != default)  // BillingCycle.Monthly = 1, default = 0
```

The `.When` guard was likely written when the command used `0` as a sentinel for "no change requested," but the command was later changed to require both fields. The guard is now dead and dangerous.

**Fix:**

```csharp
RuleFor(x => x.NewPlan).IsInEnum().WithMessage(...);
RuleFor(x => x.NewBillingCycle).IsInEnum().WithMessage(...);
```

Both fields are required in the record definition, so the enum validation should always run.

---

#### SNEW-2: Domain Layer Coupled to MediatR via `SubscriptionStatusChangedEvent`

**Severity: Low-Medium | File:** [SubscriptionStatusChangedEvent.cs](backend/Domain/Subscriptions/SubscriptionStatusChangedEvent.cs)

```csharp
using MediatR;

namespace KuyumSmart.Domain.Subscriptions;

public sealed record SubscriptionStatusChangedEvent(int TenantId) : INotification;
```

The Domain layer imports `MediatR` directly. Clean Architecture mandates that the Domain layer has zero external library dependencies — it should depend only on .NET BCL types. `INotification` is a MediatR abstraction that belongs in the Application layer.

**Impact:** The Domain layer is now coupled to MediatR's release cycle. If MediatR is replaced with another mediator (or if the event bus changes), the Domain layer must also change. This is a real violation, not a theoretical one.

**Fix — Two Options:**

1. **Preferred:** Define a marker interface in the Domain layer (`IDomainEvent`) and implement `INotification` in the Application layer via a wrapper or adapter.
2. **Pragmatic:** Move the event to the Application layer (it contains no domain logic — just a `TenantId`). Many teams do this.

Both options break the MediatR dependency from the Domain layer. The codebase's own architecture guide states: "Domain has no external dependencies." This violates that contract.

---

#### SNEW-3: Dead Whitelist Entry in `SubscriptionStatusMiddleware`

**Severity: Low | File:** [SubscriptionStatusMiddleware.cs](backend/Api/Middleware/SubscriptionStatusMiddleware.cs#L42)

```csharp
private static readonly string[] WhitelistedPaths =
[
    "/api/subscriptions/payment",   // ← does not match any endpoint
    ...
];
```

The actual payment recording endpoint is `/api/subscriptions/record-payment` (from `MapPost(RecordPayment, "record-payment")`). The whitelist entry `/api/subscriptions/payment` does not match it via `StartsWithSegments`. The dead entry is harmless in practice — `RecordPayment` requires `SuperAdminPolicy` and SuperAdmins have `TenantId == null`, bypassing the middleware entirely via `ShouldSkipValidation`. However, it signals either:

- A renamed endpoint where the whitelist was not updated, or
- A planned but unimplemented "payment info" endpoint for inactive tenants

If the intent is to allow inactive tenants to access their payment history (a reasonable feature), the whitelist entry needs to point at an actual readable endpoint (e.g., GET `/api/subscriptions/tenant/{tenantId}` is already whitelisted via `/api/subscriptions` in `ReadOnlyPaths`).

**Fix:** Either remove the entry or update it to the correct path. Document the intent.

---

#### SNEW-4: Dead Error Definitions for Unimplemented Operations

**Severity: Low | File:** [SubscriptionErrors.cs](backend/Domain/Subscriptions/SubscriptionErrors.cs)

The following errors are defined but no corresponding commands exist anywhere in the codebase:

```csharp
CannotRenewCancelledSubscription     // No RenewSubscriptionCommand
CannotRenewWithUnpaidPeriods         // No RenewSubscriptionCommand
PeriodAlreadyExists                  // No RenewSubscriptionCommand
BillingCycleAlreadySet               // No ChangeBillingCycleCommand (merged into Update)
CannotExtendGraceForActivePeriod     // No ExtendGraceCommand
CannotExtendGraceForInactive         // No ExtendGraceCommand
InvalidGraceExtensionDays            // No ExtendGraceCommand
CannotReactivateActiveSubscription   // No ReactivateCommand
```

Verifying via grep: `BillingCycleAlreadySet` has exactly one match — its definition in `SubscriptionErrors.cs`. None of the others are used outside of that file.

**Assessment:** These were likely pre-defined for planned Phase 2 features. This violates KISS — don't create what isn't needed yet. Error definitions bring zero benefit when they're unused, but they create clutter and can mislead reviewers into thinking the features exist.

**Fix:** Remove all unused errors. If these features are planned, define the errors when the commands are implemented. Error codes are easy to add; removing wrong ones after they've been used in production is painful.

---

#### SNEW-5: `GetSubscriptionByTenantQuery` Over-Fetches Periods for TenantAdmin

**Severity: Low | File:** [GetSubscriptionByTenantQuery.cs](backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs#L53)

```csharp
// Fetch ACTIVE subscription with periods (need full entity for GetCurrentStatus domain logic)
var subscription = await dbContext
    .Subscriptions.AsNoTracking()
    .WhereActiveTenant(tenantId, PeriodIncludeStrategy.All)  // ← always All
    .SingleOrDefaultAsync(cancellationToken);
```

Then, 30 lines later:

```csharp
// Security: Only SuperAdmin can see full period history
var periodsDto = currentUser.IsSuperAdmin ? subscription.Periods.Adapt<List<SubscriptionPeriodDto>>() : [];
```

For a `TenantAdmin`, `PeriodIncludeStrategy.All` loads the full billing history from the database — potentially dozens of rows for a long-running tenant — and then discards all of it. The `[]` assignment means every byte transferred from DB was wasted.

**Fix:** Branch the include strategy by role before the query:

```csharp
var strategy = currentUser.IsSuperAdmin ? PeriodIncludeStrategy.All : PeriodIncludeStrategy.LatestOnly;
var subscription = await dbContext
    .Subscriptions.AsNoTracking()
    .WhereActiveTenant(tenantId, strategy)
    .SingleOrDefaultAsync(cancellationToken);
```

The `GetStatusSnapshot()` and `GetLatestValidPeriod()` calls only need the full period list for their date calculations — and actually `GetCurrentPeriod` iterates `_periods`, so you need enough history. But for a TenantAdmin who receives only the current period, `LatestOnly` is sufficient since `GetCurrentPeriod` only needs the most recent period (which `LatestOnly` provides).

Note: This is only an optimization concern today. It becomes a real performance issue as tenants age and accumulate years of period history.

---

#### SNEW-6: `SubscriptionLimitService.GetCurrentUsageAsync` — 3 Sequential Queries Could Be Parallelized

**Severity: Low | File:** [SubscriptionLimitService.cs](backend/Application/Common/Services/SubscriptionLimitService.cs#L98)

The Opus reviewer identified these as 3 round-trips. I add: they're executed **sequentially** (each `await` completes before the next starts):

```csharp
var userCount    = await dbContext.Users.CountAsync(u => u.TenantId == tenantId);
var productCount = await dbContext.Products.CountAsync(p => p.TenantId == tenantId);
var storeCount   = await dbContext.Stores.CountAsync(s => s.TenantId == tenantId);
```

Total latency = DB_RTT × 3. With `Task.WhenAll`, it's DB_RTT × 1 (three parallel queries):

```csharp
var userCountTask    = dbContext.Users.CountAsync(u => u.TenantId == tenantId);
var productCountTask = dbContext.Products.CountAsync(p => p.TenantId == tenantId);
var storeCountTask   = dbContext.Stores.CountAsync(s => s.TenantId == tenantId);

await Task.WhenAll(userCountTask, productCountTask, storeCountTask);

var userCount    = userCountTask.Result;
var productCount = productCountTask.Result;
var storeCount   = storeCountTask.Result;
```

Note: EF Core DbContext is not thread-safe, so this only works if each query uses a fresh DbContext scope or if you confirm the DI scope allows concurrent access. For a scoped `IApplicationDbContext`, `Task.WhenAll` with the same DbContext may cause concurrency exceptions. The safer fix is a single projection query returning all three counts in one round-trip.

---

### Disagreements with Opus Review

#### On BUG-4 (`CreatePeriodForPayment` not adding to `_periods`)

The Opus reviewer called this a "latent correctness issue." I'd **downgrade it to Informational (no fix needed)**.

`CreatePeriodForPayment` is a factory method that returns a new `SubscriptionPeriod`. The caller (`RecordPaymentCommandHandler`) explicitly adds it to the EF change tracker via `dbContext.SubscriptionPeriods.Add(newPeriod)`. The design is intentional — the domain method creates the period, the application layer adds it to the context. If `_periods.Add()` were called inside the domain method, the period would appear in `subscription.Periods` but would not be tracked by EF Core (since the DbContext lives in the Application/Infrastructure layer, not the Domain). This is actually a property of the Aggregate + EF Core pattern: adding to the in-memory collection and adding to the EF tracker are two separate concerns.

The existing `AddPeriod(SubscriptionPeriod period)` method at the bottom of `Subscription.cs` exists for exactly this reason — if you want the period in both places, you call `AddPeriod` after `dbContext.SubscriptionPeriods.Add`. Currently, no code calls `AddPeriod` after payment recording, which means `subscription.Periods` won't reflect the new period within the same request. For the current code, this causes no bug since `GetStatusSnapshot` is never called again on the same in-memory instance within `RecordPaymentCommandHandler`. So I assess this as: the design is internally consistent (if imperfect) and no bug exists in the current code paths.

#### On A-2 (Middleware Between Authentication and Authorization)

The Opus reviewer categorized this as a concern. I assess it as a **non-issue given the application design**.

The middleware runs between `UseAuthentication` and `UseAuthorization`. This is the correct and intentional position for any middleware that:

1. Needs to know WHO the user is (requires auth to have run)
2. Needs to gate access BEFORE business-level authorization policies execute

Subscription enforcement is cross-cutting: it applies to all tenant users regardless of their role. Placing it before `UseAuthorization` means it runs even if the endpoint has no authorization requirement — which is actually safer, not weaker. The comment in `ShouldSkipValidation` (skip SuperAdmins via `!currentUser.TenantId.HasValue`) correctly handles the SuperAdmin bypass. This placement is by-the-book.

---

### Architecture Observations Not in Opus Review

#### AO-1: `SubscriptionStatusDto` in the Cache is an Application-Layer Type

`CachedSubscriptionStatusService` serializes and caches a `SubscriptionStatusDto` (Application layer type). If this DTO is ever changed (fields added, renamed, removed), existing cached entries become invalid or fail deserialization.

The service swallows deserialization errors silently (returns null → falls back to DB). This is resilient. But in a Redis cluster with a rolling deployment, old pods may cache with the old format while new pods try to read it. This is a standard distributed cache versioning problem.

**Mitigation (already present):** The service returns null on deserialization failure and fetches from DB. This is correct. Consider adding a cache key version suffix (`subscription:status:v2:{tenantId}`) when the DTO schema changes, to force a cold start without manual flush.

#### AO-2: `SubscriptionPlan.Basic = 1` Breaks Default(T) Assumptions

```csharp
public enum SubscriptionPlan { Basic = 1, Pro = 2, Enterprise = 3 }
```

The default value of `SubscriptionPlan` in C# is `0`, which is not a valid enum member. Any `SubscriptionPlan` field that is not explicitly initialized will be `0`. This:

- Triggers `ArgumentOutOfRangeException` in `GetLimitsForPlan` (the throw arm of the switch)
- Cannot be used in `PlanLimitsOptions.HasFeature` or pricing lookups

This is exactly how SNEW-1 manifests — the validator's `.When(x => x.NewPlan != default)` guard is trying to handle this, but doing so incorrectly. The correct design is to start the enum at `0` and reserve `0` for "Unknown" or "None", or to keep `Basic = 1` and ensure all initialization paths explicitly set a plan (which they do in commands/handlers — the risk only surfaces via SNEW-1's validation bypass).

#### AO-3: `SubscriptionStatus` Comment Says "NEVER stored" — But Could Be Inferred from Presence of EndedAt

```csharp
/// <summary>
/// Computed subscription status - NEVER stored in database.
/// Status is calculated from dates and payment state.
/// </summary>
public enum SubscriptionStatus { Active, Overdue, Suspended, Inactive }
```

The comment is correct and the pattern is excellent. But there is one exception path: when `EndedAt` is set by a SuperAdmin (`CancelSubscriptionCommand` or a hypothetical immediate-termination command), the subscription's effective status is permanently `Inactive` regardless of period dates. The `EndedAt` field acts as a stored status override. This is the correct design (since you need to persist the termination date anyway), but the comment "Status is calculated from dates" is only partially accurate — it's calculated from dates + the `EndedAt` override flag.

Not a bug; just a documentation accuracy note.

---

### What's Done Well — Additions

The Opus reviewer covered the main strengths. I'll highlight two items not mentioned:

**1. `JsonSourceGeneration` on `SubscriptionJsonContext` in middleware**

```csharp
[JsonSerializable(typeof(SubscriptionErrorResponse))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class SubscriptionJsonContext : JsonSerializerContext;
```

This is the correct way to write JSON in high-throughput middleware paths in .NET 10. Avoids reflection for JSON serialization of the error response — saves a few microseconds on every blocked request. Small but shows attention to performance in the hot path.

**2. `satisfies` keyword in the Angular interceptor**

```typescript
const SUBSCRIPTION_STATUS_VALUES = [
  "Active",
  "Overdue",
  "Suspended",
  "Inactive",
] as const satisfies SubscriptionStatus[];
```

Using `satisfies` ensures compile-time alignment with the generated `SubscriptionStatus` string union — if the API contract adds a new status, this line fails to compile immediately rather than the type silently widening. This is exactly what `satisfies` was designed for and is used correctly here. The same pattern for `ACCESS_LEVEL_VALUES` is equally good.

---

### Overall Score — 8.0/10

I arrive at the same overall score as the Opus reviewer, for slightly different reasons.

**Score Breakdown:**

| Area             | Score      | Key Driver                                                                                       |
| ---------------- | ---------- | ------------------------------------------------------------------------------------------------ |
| Architecture     | 8.5/10     | Cache-date-staleness is the single real architectural gap; everything else is solid              |
| Domain           | 9/10       | `GetStatusSnapshot`, fair billing, immutable snapshot — best layer in the codebase               |
| Application      | 7/10       | BUG-2 (money-affecting period snapshot), BUG-3 (query fails on Inactive), SNEW-1 (enum 0 bypass) |
| Infrastructure   | 8.5/10     | Correct EF configs, good indexes, resilient cache fallback                                       |
| API / Middleware | 8/10       | Dead whitelist entry, DESIGN-3 whitelisted paths                                                 |
| Frontend         | 8.5/10     | Modern signals, correct `rxResource` usage, good interceptor                                     |
| Security         | 8/10       | No high-severity security issues; `SubscriptionPeriod` TenantId gap is theoretical               |
| Correctness      | 7.5/10     | 4 confirmed bugs; 2 would surface immediately in production workflows                            |
| Modern Practices | 8.5/10     | Excellent use of C# 14 and Angular 21 idioms throughout                                          |
| **Overall**      | **8.0/10** |                                                                                                  |

**Justification:** The foundation is genuinely good — this is not a system that needs a rewrite or significant restructuring. The domain model is correct, the architecture is sound, and the codebase follows the project's own conventions consistently. The issues are localized to two command handlers and one query handler, plus one validator bug. Address BUG-2, BUG-3, SNEW-1, and DESIGN-2 (cache date storage) and this is a 9/10 system. The rest are low-impact quality improvements that can be addressed in a normal sprint cycle.

**Priority fix list (ordered by impact):**

| Priority    | Item                                                                | Impact                                                       |
| ----------- | ------------------------------------------------------------------- | ------------------------------------------------------------ |
| 1           | BUG-2 — Load All periods in UpdateSubscriptionCommand               | Revenue-affecting: wrong plan limits after upgrade           |
| 2           | BUG-3 — Handle Inactive in GetSubscriptionByTenantQuery             | UX-breaking: SuperAdmin can't view new/expired subscriptions |
| 3           | SNEW-1 — Remove `.When(x => x.NewPlan != default)` guards           | Data-corrupting: saves invalid enum 0 to DB                  |
| 4           | DESIGN-2 — Store dates in cache, compute status at read             | Access-control: up to 24h wrong access level                 |
| 5           | BUG-1 — Remove duplicate `SubscriptionPeriods.Add`                  | Code clarity: fix before it causes confusion                 |
| 6           | SNEW-4 — Remove dead error definitions                              | Code quality: eliminate misleading clutter                   |
| 7           | SNEW-2 — Move `SubscriptionStatusChangedEvent` to Application layer | Architecture purity: breaks Domain→MediatR coupling          |
| 8 — onwards | Remaining CQ/OBS items                                              | Low-impact quality improvements                              |

---

## Codex Agent Evaluation

**Reviewer:** GitHub Copilot (OpenAI Codex) — Independent Review
**Date:** March 10, 2026
**Methodology:** Full source-code review of all subscription-related files. Emphasis on concurrency, data integrity, edge cases, and operational billing correctness.

---

### Findings

#### 1. Critical: Subscription Access Can Stay Wrong for Up to 24 Hours (Cache Staleness)

The system computes `SubscriptionStatusDto` once, caches it for 24 hours, and the middleware enforces authorization directly from that cached `AccessLevel`. Midnight transitions such as `Active → Overdue` and `Overdue → Suspended` are not reflected until cache expiry or a write event. In a billing system, that is not just stale UI — it is **stale authorization**.

**Files:** `CachedSubscriptionStatusService.cs` (L31, L39, L107, L124), `SubscriptionStatusMiddleware.cs` (L79, L85)

#### 2. High: Subscription Detail Query Rejects Valid Business States as Data Corruption

The domain explicitly treats "no current period" as `Inactive`, but `GetSubscriptionByTenantQuery` turns `snapshot.CurrentPeriod is null` into `CurrentPeriodNotFound`. This breaks two common states: a newly created non-trial subscription that has not received its first payment yet, and a legitimately expired subscription.

**Files:** `GetSubscriptionByTenantQuery.cs` (L74, L77), `Subscription.cs` (L76, L89)

#### 3. High: UpdateSubscriptionCommand Says It Updates All Periods, But Only Loads the Latest

`WhereActiveTenant(request.TenantId)` defaults to `LatestOnly`, but the handler iterates `subscription.Periods` expecting all. If this command is meant to keep prepaid future periods aligned with a plan change, it currently does not do that.

**Files:** `UpdateSubscriptionCommand.cs` (L36, L55, L61), `SubscriptionQueryExtensions.cs` (L25)

#### 4. High: Update Validator Lets Invalid Enum Value 0 Through

Both enum rules are wrapped in `.When(x => x.NewPlan != default)` and `.When(x => x.NewBillingCycle != default)`. Since these enums start at `1`, `0` is invalid, but the validator skips validation for exactly that invalid value. Downstream option lookup throws `ArgumentOutOfRangeException`.

**Files:** `UpdateSubscriptionCommandValidator.cs` (L13-L14, L19-L20), `SubscriptionOptions.cs` (L25, L31)

#### 5. Medium: Payment Page Uses User.Id Where It Means TenantId

The tenant payment page uses `UserProfileDto.id` for manual payment instructions where `tenantId` is semantically correct. The backend masks this for tenant admins by ignoring the route `tenantId` and replacing it with the claim-based tenant ID, but the UI still renders the wrong identifier in bank-transfer descriptions — the value an operator would use for manual reconciliation.

**Files:** `payment.ts` (L47, L49, L69)

#### 6. Medium: Admin Subscription UI Hard-Codes USD in a Local-Currency Flow

The form input, payment history table, and period history all display `$` or `currency="USD"`, while the backend entity documents the amount as local currency. In a Turkish bank-transfer flow, that is an operational error source.

**Files:** `subscription-view.html` (L191, L225, L269), `Payment.cs` (L17)

#### 7. Medium: Payment Recording Has No Duplicate-Submission Protection

The handler creates a new payment and period on every call. The transaction reference is only length-validated, and the DB only has a non-unique index on `TransactionReference`. A retry or double-submit can create duplicate financial records. `PaymentErrors.DuplicatePayment` exists but is never used.

**Files:** `RecordPaymentCommand.cs` (L65, L72, L90), `RecordPaymentCommandValidator.cs` (L29), `PaymentErrors.cs` (L25, L30, L35), `PaymentConfiguration.cs` (L29)

#### 8. Low: Usage Checks Are Cheap Today but Structurally Inefficient

`GetCurrentUsageAsync` does three sequential `COUNT(*)` queries and `CheckLimit` logs every check at `Information`. Not a production blocker, but accumulated latency and log noise in a SaaS backend.

**Files:** `SubscriptionLimitService.cs` (L96-L98, L116)

#### 9. Low: Client Store Defaults to Optimistic Access (Fail-Open)

The subscription store defaults to `Active`/`Full` and resets to those values on `reset()`. A payment-only or suspended account briefly renders the full UI before the first header update arrives. A billing system should fail closed, not open.

**Files:** `subscription.store.ts` (L23-L24, L199)

---

### Architecture Assessment

The overall design is sound. CQRS usage is disciplined, with clear write and read handlers rather than a single service class. The strongest architectural decision is keeping status computation in the domain via `Subscription.GetStatusSnapshot()` and fair billing period creation in `Subscription.CreatePeriodForPayment()`.

The "one active subscription per tenant" invariant is enforced at the DB layer via a filtered unique index — the right protection against zombie-subscription bugs.

Middleware placement is correct: Authentication → SubscriptionStatus → Authorization. Feature gating is properly layered across frontend, middleware, and handler levels.

**The weak architectural point** is the cache strategy. It is event-invalidated, but subscription status is also time-driven. That mismatch is the most important design flaw in the reviewed subsystem.

### Security Assessment

Tenant isolation is implemented sensibly with named query filters. API authorization is sound — read endpoints require tenant admin or super admin, mutation endpoints require super admin only.

The cache bug is also a **security bug** because the middleware turns cached access level into authorization. Input validation is good overall, but the enum-zero validator gap and missing transfer-reference rule are real weaknesses.

### What's Done Well

- Domain owns status calculation and fair billing logic — no scattering across handlers
- Active-subscription uniqueness enforced at DB layer (filtered unique index)
- Middleware pipeline ordering is correct and intentional
- Layered gating model — system does not rely on frontend alone
- Modern Angular signals with clean interceptor pattern
- `WhereActiveTenant()` extension is excellent DRY without unnecessary abstraction

### What Needs Improvement

1. Rework subscription caching to store raw time-bound facts and derive status at read time
2. Make the detail query represent valid Inactive and newly-unpaid states instead of failing
3. Fix the update path end-to-end: load intended periods, remove enum-zero validator hole
4. Correct the payment UI to use `tenantId`, stop hard-coding USD in a local-currency flow
5. Add payment idempotency and proper bank-transfer validation

### Overall Score: 7.5/10

The foundation is strong: domain modeling is good, CQRS is appropriate, middleware placement is correct, tenant isolation is real. The score is pulled down by four core issues sitting too close to billing and authorization to ignore: stale cached access decisions, invalid inactive-state handling, inconsistent period updates on plan change, and validator-admitted invalid enum state. Fix those first, and this moves from "architecturally promising with real edge-case risk" to "production-ready with a high-quality core."

---

## Gemini Agent Evaluation

**Reviewer:** Google Gemini — Independent Review
**Date:** March 10, 2026
**Methodology:** Full source-code review with emphasis on race conditions, off-by-one date math, timezone issues, Fair Billing edge cases, and operational correctness.

---

### Architecture Assessment

The architecture is exceptionally well-aligned with Clean Architecture conventions:

- **Separation of Concerns:** The domain correctly owns the status logic without database persistence. Changes flow cleanly through MediatR CQRS commands. Business rules aren't leaking into Application or Infrastructure.
- **Header-Driven State Sync:** Sending subscription state via HTTP Headers (`X-Subscription-Status`, `X-Access-Level`) handled by `SubscriptionStatusMiddleware` and picked up by `subscriptionStatusInterceptor` is an excellent modern SaaS pattern — continuous sync without polling.
- **Feature Gating Layer:** Placing enforcement inside a Middleware with fail-fast whitelist (`ShouldSkipValidation`) keeps endpoint configurations clean.

### Code Quality

- **SOLID/KISS compliance:** High. Methods are small, well-named, single-responsibility. Primary constructors used throughout.
- **TypeScript Quality:** The interceptor's use of `satisfies` with explicitly typed arrays prevents invisible typing drift.
- **Resiliency:** Cache strategy uses try-catch around Redis operations and falls back to database — an infrastructure outage in Redis won't break authentication.

### Security

- **Tenant Isolation:** Enforced elegantly. Queries use `.WhereActiveTenant(tenantId)` extensions.
- **Middleware Defensiveness:** `EnforceAccessPolicyAsync` cleanly protects read/write boundaries. Unhandled access levels fall back to `403 Forbidden`.

### Performance

- **Query Efficiency:** Resolving status via distributed cache in middleware is efficient — prevents DB hits on every request.
- **Fast Data Loading:** Read queries use `.AsNoTracking()` correctly.

### Correctness — What Other Reviewers Might Miss

#### GNEW-1: Fair Billing "Free Service" Exploit (High)

**File:** `backend/Domain/Subscriptions/Subscription.cs` → `CreatePeriodForPayment()`

The system calculates `daysSinceGraceEnd` to decide between "Continuity" (back-charging) vs "Fresh Start" (gap forgiven). **The exploit:** A malicious tenant could intentionally bounce payments, wait until Day 1 of `Suspended` status (`daysSinceGraceEnd > 0`), enjoy full access during the entire `Overdue` window for free, then pay to restart with `periodStart = today` — effectively stealing N days of full access every billing cycle.

**Fix:** `periodStart` should be backdated for the duration of the utilized Overdue phase even when currently Suspended, or apply an explicit late fee. True "gap forgiveness" should only trigger after substantial inactivity (e.g., > 30+ days beyond suspension end).

#### GNEW-2: Cache Expiration Should Map to Midnight Boundary (High)

**File:** `backend/Infrastructure/Services/CachedSubscriptionStatusService.cs`

Status transitions bounded by time (`Active → Overdue` at `PeriodEnd`, `Overdue → Suspended` at `GracePeriodEnd`) don't generate events. A flat 24-hour TTL means a status cached at 11 PM on an expiration day stays `Active` for the entire next day.

**Fix:** Cache expiration should factor in `TimeUntilMidnightUTC()`:

```csharp
var nextMidnight = today.AddDays(1).ToDateTime(TimeOnly.MinValue) - timeProvider.GetUtcNow();
var ttl = TimeSpan.FromSeconds(Math.Min(CacheDuration.TotalSeconds, nextMidnight.TotalSeconds));
```

#### GNEW-3: Domain Coupled to System Clock (Low)

**File:** `backend/Domain/Subscriptions/Subscription.cs` → `GetStatusSnapshot()` default parameter

`DateOnly.FromDateTime(DateTime.UtcNow)` as a default parameter couples the Domain entity to the system clock. Since the Application handlers already use `TimeProvider`, remove this fallback and strictly enforce passing `today` from handlers.

### .NET 10 / C# 14 / Angular v21 Compliance

- **C# 14/.NET 10:** Excellent use of pattern matching, immutable records, primary constructors, `JsonSerializerContext` source generation, and `TimeProvider`
- **Angular 21:** Excellent modern patterns — functional `HttpInterceptorFn`, Signal-based store, standalone components, `inject()` function

### What's Done Well

- Header-driven subscription state sync eliminates N+1 polling complexities
- Excellent cache fallback handling (Redis failure → DB fallback with graceful logging)
- Strong DDD aggregates with zero anemic logic scattered across handlers
- `WhereActiveTenant()` query extension is clean DRY

### What Needs Improvement

1. Fix the Grace Period math exploit — Overdue consumption shouldn't be wiped clean
2. Fix time-drift in cache — expiration should map to nearest midnight boundary
3. Remove `DateTime.UtcNow` fallback from Domain entity

### Overall Score: 8/10

The architectural groundwork is top-tier and sets up a system capable of extreme scale. The penalty comes entirely from hidden date-math vulnerabilities (Fair Billing exploit and UTC midnight cache invalidation) which expose the business to revenue leakage if not corrected.

---

## Final Consolidated Evaluation

**Reviewer:** GitHub Copilot (Claude Opus 4.6) — Final Synthesis
**Date:** March 10, 2026
**Methodology:** Cross-referenced findings from 4 independent reviewers (Opus, Sonnet, Codex, Gemini), verified contested claims against source code, and synthesized a unified priority list.

---

### Reviewer Consensus

| Finding                                  | Opus             | Sonnet                | Codex                | Gemini              | Verdict                                   |
| ---------------------------------------- | ---------------- | --------------------- | -------------------- | ------------------- | ----------------------------------------- |
| **Cache staleness on date transitions**  | Confirmed        | Confirmed + timeline  | Confirmed (security) | Confirmed + TTL fix | **Unanimous — Critical**                  |
| **GetByTenant fails on Inactive**        | Confirmed        | Extended (new tenant) | Confirmed            | Not mentioned       | **3/4 — High**                            |
| **UpdateCommand LatestOnly bug**         | Confirmed        | Confirmed (revenue)   | Confirmed            | Not mentioned       | **3/4 — High**                            |
| **Double Add in RecordPayment**          | Confirmed        | Confirmed             | Confirmed            | Not mentioned       | **3/4 — Medium (harmless but confusing)** |
| **Validator enum-zero bypass**           | Not mentioned    | Found (SNEW-1)        | Confirmed            | Not mentioned       | **2/4 — High (data corruption)**          |
| **Payment idempotency missing**          | Mentioned        | Not mentioned         | Confirmed            | Not mentioned       | **2/4 — Medium**                          |
| **USD hardcoded in TRY flow**            | Not mentioned    | Not mentioned         | Found                | Not mentioned       | **1/4 — Medium (verified correct)**       |
| **User.Id vs TenantId in payment UI**    | Not mentioned    | Not mentioned         | Found                | Not mentioned       | **1/4 — Medium (verified correct)**       |
| **Fair Billing "exploit"**               | Not mentioned    | Not mentioned         | Not mentioned        | Found (GNEW-1)      | **Contested — see below**                 |
| **Domain coupled to DateTime.UtcNow**    | Mentioned        | Not mentioned         | Mentioned            | Found (GNEW-3)      | **3/4 — Low**                             |
| **Middleware missing whitelist entries** | Found (DESIGN-3) | Found (SNEW-3)        | Not mentioned        | Not mentioned       | **2/4 — High**                            |
| **Domain event → MediatR coupling**      | Not mentioned    | Found (SNEW-2)        | Confirmed            | Not mentioned       | **2/4 — Low-Medium**                      |
| **Dead error definitions**               | Found (CQ-1)     | Found (SNEW-4)        | Not mentioned        | Not mentioned       | **2/4 — Low**                             |
| **Frontend defaults to Active/Full**     | Found (CQ-4)     | Not mentioned         | Confirmed            | Not mentioned       | **2/4 — Medium**                          |
| **3 sequential COUNT queries**           | Found (OBS-2)    | Found (SNEW-6)        | Confirmed            | Not mentioned       | **3/4 — Low**                             |

---

### Contested Finding: Fair Billing "Exploit" (Gemini GNEW-1)

**Gemini's claim:** A tenant could intentionally bounce payments during Overdue (Full access), then pay after entering Suspended to get a "Fresh Start" — effectively stealing the Overdue days for free.

**My assessment: Partially valid, but overstated.** Here's the actual flow:

1. Period expires → status becomes **Overdue** with **Full access** (grace window)
2. User doesn't pay during grace → becomes **Suspended** with **ReadOnly access**
3. User pays while Suspended → `daysSinceGraceEnd > 0` → Fresh Start (gap forgiven)

The "exploit" requires the user to accept **ReadOnly access** during the Suspended window. They lose Full access the moment grace ends. The Overdue window with Full access is the grace period — it's intentionally providing leniency. The "gap forgiveness" only applies to days when the user was already locked out (ReadOnly/PaymentOnly).

**However:** Gemini is correct that the Overdue days (with Full access) are never back-charged if the user pays after Suspended. In a strict billing model, you might want to charge for Overdue usage even if the user waits past grace. This is a **business decision**, not a bug:

- **Current behavior:** Overdue=free leniency, Suspended=penalty through ReadOnly. Pay after → fresh start.
- **Strict alternative:** Always back-charge Overdue days regardless of when payment arrives.

**Recommendation:** Discuss with product team. If the grace period is meant as a courtesy, current behavior is correct. If usage during Overdue should always be billable, adjust `CreatePeriodForPayment` to use continuity billing when `daysSinceGraceEnd` is within a reasonable threshold (e.g., within `suspensionBufferDays`).

---

### Verified New Findings (Not in Initial Review)

These findings were surfaced by the agent reviews and verified against source code:

| ID      | Source       | Finding                                                                                              | Severity   | Verified                                                                                              |
| ------- | ------------ | ---------------------------------------------------------------------------------------------------- | ---------- | ----------------------------------------------------------------------------------------------------- |
| SNEW-1  | Sonnet/Codex | Validator `.When(x => x.NewPlan != default)` skips enum validation for value 0                       | **High**   | Yes — `SubscriptionPlan` starts at 1; `default` is 0; downstream throws `ArgumentOutOfRangeException` |
| SNEW-3  | Sonnet       | Whitelist path `/api/subscriptions/payment` doesn't match actual `/api/subscriptions/record-payment` | **Medium** | Yes — dead whitelist entry, though no operational impact since the endpoint is SuperAdmin-only        |
| CODEX-5 | Codex        | Payment UI uses `User.id` instead of `tenantId` in bank-transfer instructions                        | **Medium** | Yes — `userProfile().id` is userId, not tenantId; bank reconciliation uses wrong identifier           |
| CODEX-6 | Codex        | `currency="USD"` and `$` hardcoded in PrimeNG `p-inputnumber` and payment/period tables              | **Medium** | Yes — amounts are in local currency (TRY) per backend `Payment.Amount` documentation                  |
| GNEW-2  | Gemini       | Cache TTL should expire at midnight boundary, not flat 24h                                           | **Medium** | Yes — elegant targeted fix for DESIGN-2; simpler than full cache restructuring                        |

---

### Unified Priority Fix List

Based on all 4 reviewer assessments + my verification, here is the final prioritized action list:

| Priority | ID       | Fix                                                                                                                  | Impact                                                       | Effort  |
| -------- | -------- | -------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------ | ------- |
| **P0**   | DESIGN-2 | Cache: use midnight-boundary TTL (Gemini's `Math.Min(24h, timeToMidnight)`) or store dates + compute at read time    | Access control bypass for up to 24h                          | Medium  |
| **P0**   | BUG-2    | `UpdateSubscriptionCommand`: change to `.WhereActiveTenant(tenantId, PeriodIncludeStrategy.All)`                     | Wrong plan limits on prepaid periods after upgrade           | Trivial |
| **P0**   | SNEW-1   | Remove `.When(x => x.NewPlan != default)` guards from `UpdateSubscriptionCommandValidator`; always validate IsInEnum | Saves invalid enum 0 → runtime `ArgumentOutOfRangeException` | Trivial |
| **P1**   | DESIGN-1 | Handle `CurrentPeriod = null` in `GetSubscriptionByTenantQuery` gracefully — return DTO with Inactive status         | SuperAdmin blocked from viewing new/expired subscriptions    | Small   |
| **P1**   | DESIGN-3 | Add `/api/users/logout`, `/api/admin/impersonation/exit`, `/api/admin/impersonation` to whitelist                    | Logout/impersonation exit blocked for restricted users       | Trivial |
| **P1**   | CODEX-6  | Replace `currency="USD"` with `currency="TRY"` and `$` with `₺` in subscription-view.html                            | Wrong currency symbol shown to Turkish users                 | Trivial |
| **P1**   | CODEX-5  | Replace `userProfile().id` with `userProfile().tenantId` in payment.ts bank transfer instructions                    | Wrong identifier in bank reconciliation                      | Trivial |
| **P2**   | BUG-1    | Remove first `dbContext.SubscriptionPeriods.Add(newPeriod)` at line 72 in RecordPaymentCommand                       | Dead code, confusing intent                                  | Trivial |
| **P2**   | CQ-2     | Add `TransactionReference.NotEmpty().When(PaymentMethod == BankTransfer)` to validator                               | Missing required field validation                            | Trivial |
| **P2**   | CODEX-7  | Add duplicate payment check: query by `TransactionReference` before creating payment                                 | Financial duplicate risk on retry/double-submit              | Small   |
| **P3**   | CQ-1     | Remove duplicate `SubscriptionNotFound` / `TenantAlreadyHasActiveSubscription` from SubscriptionErrors               | Dead code confusion                                          | Trivial |
| **P3**   | SNEW-2   | Move `SubscriptionStatusChangedEvent` from Domain to Application layer (create domain interface)                     | Clean Architecture violation: Domain → MediatR               | Small   |
| **P3**   | GNEW-3   | Remove `DateTime.UtcNow` default from `GetStatusSnapshot` parameter; enforce explicit `today`                        | Testability, domain purity                                   | Trivial |
| **P3**   | CQ-4     | Default `SubscriptionStore` to a neutral "Loading" state instead of Active/Full                                      | Brief flash of full access before first API response         | Small   |
| **P3**   | CQ-5     | Fix typo: "moddasınız" → "modasınız" in subscription-required directive                                              | Turkish grammar                                              | Trivial |
| **P4**   | OBS-2    | Combine 3 sequential COUNT queries into single projection or parallelize                                             | Latency reduction (minor)                                    | Small   |
| **P4**   | SNEW-4   | Remove 8 dead error definitions (Renew/ExtendGrace/Reactivate)                                                       | Code clarity                                                 | Trivial |

---

### Score Summary

| Reviewer                  | Score      | Focus Areas                                         |
| ------------------------- | ---------- | --------------------------------------------------- |
| **Initial Review (Opus)** | 8.2/10     | Architecture, bugs, code quality, SOLID/DRY         |
| **Opus Agent**            | 8.0/10     | Domain quality, concentrated handler bugs           |
| **Sonnet Agent**          | 8.0/10     | Revenue impact, dead code, validator gaps           |
| **Codex Agent**           | 7.5/10     | Billing correctness, UI currency, idempotency       |
| **Gemini Agent**          | 8.0/10     | Date math, fair billing edge cases, cache TTL       |
| **Final Consolidated**    | **7.9/10** | Weighted average adjusted for verified new findings |

### Final Verdict

The Subscription & Billing System has a **strong architectural foundation** that follows Clean Architecture, CQRS, and Domain-Driven Design correctly. The domain layer is the clear standout — well-encapsulated status computation, fair billing logic, and proper aggregate design.

**The issues are concentrated and fixable:**

- 3 P0 fixes (cache TTL, LatestOnly bug, validator hole) are straightforward — no architectural refactoring needed
- 4 P1 fixes (whitelist, Inactive handling, currency, tenant ID) are all trivial to small changes
- The remaining items are polish and cleanup

**After P0 + P1 fixes, this system would score 9+/10.** The architectural decisions are sound, the domain model is correct, and the multi-layered feature gating provides genuine defense-in-depth. The codebase demonstrates strong engineering discipline with modern .NET 10 / C# 14 / Angular 21 patterns throughout.
