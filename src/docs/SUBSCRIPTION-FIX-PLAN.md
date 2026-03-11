# Subscription & Billing System — Fix Plan

> **Source:** [SUBSCRIPTION-CODE-REVIEW.md](SUBSCRIPTION-CODE-REVIEW.md) — 17 issues identified across 5 reviewers  
> **Target:** Committable, step-by-step implementation plan with exact code changes  
> **Created:** February 2026

---

## How to Use This Document

- Each section is a **single committable unit** (one commit = one fix)
- Checkboxes track progress: `- [ ]` not started, `- [x]` completed
- Code blocks show **BEFORE → AFTER** with exact file paths and line references
- Fixes are ordered by priority (P0 first → P4 last)
- Some fixes can be grouped into one commit if they touch the same file

---

## Commit 1 — P2: Redesign Payment-Period Relationship & Fix BUG-2 / BUG-1

> ⬇️ **Priority downgraded P0 → P2:** BUG-2 only affects `PlanSnapshot` (display history), not access control. `subscription.Plan` is updated correctly regardless.

**Problems fixed (BUG-2, BUG-1, plus architectural improvements):**

1. **BUG-2:** `UpdateSubscriptionCommand` foreach overwrote PlanSnapshot on **all** periods, destroying billing history.
2. **BUG-1:** Duplicate `SubscriptionPeriods.Add()` call in `RecordPaymentCommand`.
3. **FK direction:** `SubscriptionPeriod.PaymentId` (1-to-1) was incorrect — one period can have multiple payments (primary + supplementary upgrade payment). Flipped to `Payment.SubscriptionPeriodId` (many-to-one).
4. **No supplementary payment support:** PeriodCount=0 was not allowed, preventing recording of upgrade price differences.

**Design principle: "Plan = Access, Payment = Record"**

- `subscription.Plan` controls access (read by `CachedSubscriptionStatusService`)
- `PlanSnapshot` is immutable billing history — set once by `CreatePeriodForPayment`, never mutated
- `UpdateSubscriptionCommand` only changes Plan/BillingCycle, does NOT touch periods
- Supplementary payments (PeriodCount=0) link to the latest existing period without creating a new one

- [x] **Backend changes**
- [x] **Frontend changes**

### 1.1 UpdateSubscriptionCommand — Remove foreach entirely

**File:** `backend/Application/Subscriptions/Update/UpdateSubscriptionCommand.cs`

**BEFORE:**

```csharp
var subscription = await dbContext
    .Subscriptions.WhereActiveTenant(request.TenantId)
    .SingleOrDefaultAsync(cancellationToken);
// ...
    foreach (var period in subscription.Periods)
    {
        period.PlanSnapshot = request.NewPlan;
    }
```

**AFTER:**

```csharp
var subscription = await dbContext
    .Subscriptions.WhereActiveTenant(request.TenantId, PeriodIncludeStrategy.None)
    .SingleOrDefaultAsync(cancellationToken);
// ...
    // PlanSnapshot on existing periods is NOT updated — it records what was paid for.
    // Next payment will automatically get the new plan via CreatePeriodForPayment.
    if (request.NewPlan != subscription.Plan)
        subscription.Plan = request.NewPlan;

    if (request.NewBillingCycle != subscription.BillingCycle)
        subscription.BillingCycle = request.NewBillingCycle;
```

**Rationale:** PlanSnapshot is set by `CreatePeriodForPayment` (which copies `subscription.Plan` at that moment). Past periods represent what was paid for and must not be rewritten. There is no need to modify any periods — the next payment recording will naturally use the updated Plan.

### 1.2 FK Flip: Payment.SubscriptionPeriodId (many-to-one)

**Files changed:**

- `backend/Domain/Subscriptions/SubscriptionPeriod.cs` — Removed `PaymentId`, added `IReadOnlyCollection<Payment> Payments`
- `backend/Domain/Payments/Payment.cs` — Added `int? SubscriptionPeriodId` + `SubscriptionPeriod? Period`
- `backend/Infrastructure/Data/Configurations/PaymentConfiguration.cs` — `HasOne(p => p.Period).WithMany(sp => sp.Payments).HasForeignKey(p => p.SubscriptionPeriodId).OnDelete(SetNull)`
- `backend/Infrastructure/Data/Configurations/SubscriptionPeriodConfiguration.cs` — Removed PaymentId config, simplified index
- `backend/Domain/Subscriptions/Subscription.cs` — `PaymentId is null` → `Payments.Count == 0`, `PaymentId != null` → `Payments.Count > 0`
- `backend/Application/Subscriptions/Common/SubscriptionQueryExtensions.cs` — Added `.ThenInclude(p => p.Payments)`
- `backend/Application/Admin/GetAllTenantsQuery.cs` — `p.PaymentId != null` → `p.Payments.Any()`
- EF Migration: `20260310222158_FlipPaymentPeriodRelationship.cs` with data migration SQL

### 1.3 RecordPaymentCommand — Supplementary payments (PeriodCount=0)

**File:** `backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs`

**BEFORE:** Payment always created a new period. Duplicate `SubscriptionPeriods.Add()` call. 1-to-1 relationship via `newPeriod.Payment = payment`.

**AFTER:**

```csharp
if (request.PeriodCount > 0)
{
    // Standard payment: create a new billing period
    var newPeriod = subscription.CreatePeriodForPayment(...);
    payment.Period = newPeriod;  // FK from Payment side (many-to-one)
    dbContext.SubscriptionPeriods.Add(newPeriod);
}
else
{
    // Supplementary payment (PeriodCount=0): no new period.
    // Link to latest period for reporting/UI grouping.
    var latestPeriod = subscription.Periods
        .OrderByDescending(p => p.PeriodStart)
        .FirstOrDefault();
    if (latestPeriod is not null)
        payment.Period = latestPeriod;
    dbContext.Payments.Add(payment);
}
```

**Validator:** `PeriodCount.GreaterThanOrEqualTo(0)` (was `GreaterThan(0)`)

### 1.4 Frontend — Supplementary payment support

**Files changed:**

- `angular/src/app/features/admin/subscription/subscription-view/subscription-view.ts` — `Validators.min(0)` on periodCount, supplementary preview handling
- `angular/src/app/features/admin/subscription/subscription-view/subscription-view.html` — `[min]="0"`, conditional preview display for supplementary vs normal
- `angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json` — Added `periodCountHint`, `previewSupplementary`, `supplementaryLabel` keys

### 5-Month Scenario

| Month | Action                                     | Periods                            | Payments                              |
| ----- | ------------------------------------------ | ---------------------------------- | ------------------------------------- |
| Jan   | Record 1x Monthly (Basic 299₺)             | Jan→Jan (PlanSnapshot=Basic, 299₺) | P1: 299₺ → Period Jan                 |
| Mar   | Upgrade to Pro                             | No period change                   | —                                     |
| Mar   | Record supplementary (PeriodCount=0, 700₺) | —                                  | P2: 700₺ → Period Jan (supplementary) |
| Mar   | Record 3x Monthly (Pro 999₺ each = 2997₺)  | Feb→Apr (PlanSnapshot=Pro, 2997₺)  | P3: 2997₺ → Period Feb→Apr            |
| Jun   | Record 1x Monthly (Pro 999₺)               | May→May (PlanSnapshot=Pro, 999₺)   | P4: 999₺ → Period May                 |

**Commit message:** `fix(subscriptions): redesign payment-period as many-to-one, immutable PlanSnapshot, supplementary payments (#BUG-2, #BUG-1)`

---

## Commit 2 — P0: Remove .When(default) Guards from Validator (SNEW-1)

**Problem:** `.When(x => x.NewPlan != default)` skips `IsInEnum()` validation when `NewPlan == 0`. Since the enum starts at `1` (Basic=1), the value `0` passes through unvalidated and can cause `ArgumentOutOfRangeException` at runtime.

**Impact:** Invalid enum value 0 reaches the command handler, potential runtime crash.

- [x] **File:** `backend/Application/Subscriptions/Update/UpdateSubscriptionCommandValidator.cs` — Lines 13-22

**BEFORE:**

```csharp
        RuleFor(x => x.NewPlan)
            .IsInEnum()
            .When(x => x.NewPlan != default)
            .WithMessage(localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(localizer["PropertyName.NewPlan"]);

        RuleFor(x => x.NewBillingCycle)
            .IsInEnum()
            .When(x => x.NewBillingCycle != default)
            .WithMessage(localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(localizer["PropertyName.NewBillingCycle"]);
```

**AFTER:**

```csharp
        RuleFor(x => x.NewPlan)
            .IsInEnum()
            .WithMessage(localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(localizer["PropertyName.NewPlan"]);

        RuleFor(x => x.NewBillingCycle)
            .IsInEnum()
            .WithMessage(localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(localizer["PropertyName.NewBillingCycle"]);
```

**Commit message:** `fix(subscriptions): remove .When(default) validator bypass for enums (#SNEW-1)`

---

## Commit 3 — P0: Cache Midnight-Boundary TTL (DESIGN-2)

**Problem:** `CachedSubscriptionStatusService` uses a flat 24-hour cache TTL. If a tenant's subscription status changes at midnight (e.g., Active → Overdue when PeriodEnd passes), the cached status can be stale for up to 24 hours. Users could retain Full access for hours after their subscription expires.

**Impact:** Access control bypass for up to 24 hours at date boundaries.

- [x] **File:** `backend/Infrastructure/Services/CachedSubscriptionStatusService.cs`

### Step 3a: Add `TimeProvider` to constructor and update cache duration logic

**BEFORE (lines 23-33):**

```csharp
public sealed class CachedSubscriptionStatusService(
    IApplicationDbContext dbContext,
    IDistributedCache cache,
    IOptions<SubscriptionOptions> subscriptionOptions,
    ILogger<CachedSubscriptionStatusService> logger
) : ISubscriptionStatusService
{
    // Cache duration: 24h as safety fallback (primary invalidation is event-driven)
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);
```

**AFTER:**

```csharp
public sealed class CachedSubscriptionStatusService(
    IApplicationDbContext dbContext,
    IDistributedCache cache,
    IOptions<SubscriptionOptions> subscriptionOptions,
    TimeProvider timeProvider,
    ILogger<CachedSubscriptionStatusService> logger
) : ISubscriptionStatusService
{
    private static readonly TimeSpan MaxCacheDuration = TimeSpan.FromHours(24);
```

### Step 3b: Update `SetCacheAsync` to compute midnight-boundary TTL

**BEFORE (lines 119-133):**

```csharp
    private async Task SetCacheAsync(string key, SubscriptionStatusDto info)
    {
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(info, JsonOptions);
            var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheDuration };

            await cache.SetAsync(key, bytes, options);
            logger.LogDebug("Cached subscription status with key {CacheKey}", key);
        }
        catch (Exception ex)
        {
            // Don't throw on cache write errors
            logger.LogWarning(ex, "Failed to cache subscription status for key {CacheKey}", key);
        }
    }
```

**AFTER:**

```csharp
    private async Task SetCacheAsync(string key, SubscriptionStatusDto info)
    {
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(info, JsonOptions);
            var ttl = ComputeCacheTtl();
            var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl };

            await cache.SetAsync(key, bytes, options);
            logger.LogDebug("Cached subscription status with key {CacheKey}, TTL {Ttl}", key, ttl);
        }
        catch (Exception ex)
        {
            // Don't throw on cache write errors
            logger.LogWarning(ex, "Failed to cache subscription status for key {CacheKey}", key);
        }
    }

    /// <summary>
    /// Computes cache TTL as the minimum of 24 hours and time until next midnight UTC.
    /// Subscription status transitions happen at date boundaries (PeriodEnd, GracePeriodEnd),
    /// so the cache must expire by midnight to ensure fresh status computation.
    /// </summary>
    private TimeSpan ComputeCacheTtl()
    {
        var now = timeProvider.GetUtcNow();
        var nextMidnight = now.Date.AddDays(1);
        var timeUntilMidnight = nextMidnight - now;

        // Ensure at least 1 minute TTL to avoid rapid cache churn near midnight
        if (timeUntilMidnight < TimeSpan.FromMinutes(1))
            timeUntilMidnight = TimeSpan.FromMinutes(1);

        return timeUntilMidnight < MaxCacheDuration ? timeUntilMidnight : MaxCacheDuration;
    }
```

### Step 3c: Update class-level comment

**BEFORE (lines 12-21):**

```csharp
/// <summary>
/// Cached subscription status service using IDistributedCache
/// Uses distributed memory cache in development, Redis-ready for production
/// </summary>
/// <remarks>
/// Cache invalidation strategy: Event-driven only (not time-based)
/// - Cache duration is set to 24 hours as a safety fallback
/// - Primary invalidation happens via SubscriptionStatusChangedEvent
/// - Events are published on: payment, upgrade, cancel, billing cycle change
/// This ensures near-instant status updates while minimizing DB hits
/// </remarks>
```

**AFTER:**

```csharp
/// <summary>
/// Cached subscription status service using IDistributedCache
/// Uses distributed memory cache in development, Redis-ready for production
/// </summary>
/// <remarks>
/// Cache invalidation strategy: Event-driven + midnight-boundary TTL
/// - Primary invalidation happens via SubscriptionStatusChangedEvent
/// - Events are published on: payment, upgrade, cancel, billing cycle change
/// - TTL is capped at time-until-midnight-UTC to ensure date-boundary transitions
///   (Active → Overdue, Overdue → Suspended) are picked up without event triggers
/// This ensures near-instant status updates while minimizing DB hits
/// </remarks>
```

### Step 3d: Pass `referenceDate` to `GetStatusSnapshot` in `FetchFromDatabaseAsync`

**BEFORE (line 107):**

```csharp
        var snapshot = subscription.GetStatusSnapshot(suspensionBufferDays: _suspensionPeriodDays);
```

**AFTER:**

```csharp
        var now = DateOnly.FromDateTime(timeProvider.GetUtcNow().DateTime);
        var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, now);
```

**Commit message:** `fix(subscriptions): use midnight-boundary cache TTL + TimeProvider (#DESIGN-2)`

---

## Commit 4 — P1: Handle Null CurrentPeriod in GetSubscriptionByTenantQuery (DESIGN-1)

**Problem:** When a subscription is Inactive (all periods expired beyond the suspension buffer), `GetStatusSnapshot()` returns `CurrentPeriod = null`. The handler treats this as a data integrity error and returns failure. A TenantAdmin cannot view their own subscription details when Inactive — the exact moment they need it most.

**Impact:** SuperAdmin/TenantAdmin blocked from viewing expired subscriptions.

- [x] **File:** `backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs` — Lines 74-121

**BEFORE:**

```csharp
        var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, now);

        if (snapshot.CurrentPeriod is null)
        {
            // Data integrity issue: No current period found for today (even with grace/suspension buffer)
            return Result.Failure<SubscriptionDetailDto?>(SubscriptionErrors.CurrentPeriodNotFound);
        }

        // Mapster for current period
        var currentPeriodDto = snapshot.CurrentPeriod.Adapt<SubscriptionPeriodDto>();

        // Security: Only SuperAdmin can see full period history
        // TenantAdmin only needs current period (already in currentPeriodDto)
        var periodsDto = currentUser.IsSuperAdmin ? subscription.Periods.Adapt<List<SubscriptionPeriodDto>>() : [];

        // Days until expiry & Paid until date (based on LATEST PAID OR TRIAL period's PeriodEnd)
        int? daysUntilExpiry = null;
        DateOnly? paidUntilDate = null;
        if (snapshot.Status is SubscriptionStatus.Active or SubscriptionStatus.Overdue)
        {
            // Use domain method for consistent logic across queries
            var latestValidPeriod = subscription.GetLatestValidPeriod();

            if (latestValidPeriod is not null)
            {
                daysUntilExpiry = latestValidPeriod.GetDaysUntilExpiry(now);
                paidUntilDate = latestValidPeriod.PeriodEnd;
            }
        }

        // Get current usage information
        var usage = await subscriptionLimitService.GetCurrentUsageAsync(tenantId);

        // Get standard price for current plan
        var standardPrice = subscriptionOptions.Value.GetMonthlyPrice(subscription.Plan);

        return Result.Success<SubscriptionDetailDto?>(
            new SubscriptionDetailDto
            {
                Subscription = subscriptionDto,
                Periods = periodsDto,
                Payments = paymentsDto,
                CurrentStatus = snapshot.Status,
                AccessLevel = snapshot.AccessLevel,
                DaysUntilExpiry = daysUntilExpiry,
                PaidUntilDate = paidUntilDate,
                CurrentPeriod = currentPeriodDto,
                Usage = usage,
                StandardPrice = standardPrice,
            }
        );
```

**AFTER:**

```csharp
        var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, now);

        // CurrentPeriod can be null for Inactive subscriptions (all periods expired)
        // This is NOT a data integrity issue — it's the expected state for expired/new subscriptions
        var currentPeriodDto = snapshot.CurrentPeriod?.Adapt<SubscriptionPeriodDto>();

        // Security: Only SuperAdmin can see full period history
        // TenantAdmin only needs current period (already in currentPeriodDto)
        var periodsDto = currentUser.IsSuperAdmin ? subscription.Periods.Adapt<List<SubscriptionPeriodDto>>() : [];

        // Days until expiry & Paid until date (based on LATEST PAID OR TRIAL period's PeriodEnd)
        int? daysUntilExpiry = null;
        DateOnly? paidUntilDate = null;
        if (snapshot.Status is SubscriptionStatus.Active or SubscriptionStatus.Overdue)
        {
            // Use domain method for consistent logic across queries
            var latestValidPeriod = subscription.GetLatestValidPeriod();

            if (latestValidPeriod is not null)
            {
                daysUntilExpiry = latestValidPeriod.GetDaysUntilExpiry(now);
                paidUntilDate = latestValidPeriod.PeriodEnd;
            }
        }

        // Get current usage information
        var usage = await subscriptionLimitService.GetCurrentUsageAsync(tenantId);

        // Get standard price for current plan
        var standardPrice = subscriptionOptions.Value.GetMonthlyPrice(subscription.Plan);

        return Result.Success<SubscriptionDetailDto?>(
            new SubscriptionDetailDto
            {
                Subscription = subscriptionDto,
                Periods = periodsDto,
                Payments = paymentsDto,
                CurrentStatus = snapshot.Status,
                AccessLevel = snapshot.AccessLevel,
                DaysUntilExpiry = daysUntilExpiry,
                PaidUntilDate = paidUntilDate,
                CurrentPeriod = currentPeriodDto,
                Usage = usage,
                StandardPrice = standardPrice,
            }
        );
```

**Commit message:** `fix(subscriptions): handle null CurrentPeriod gracefully for Inactive state (#DESIGN-1)`

---

## Commit 5 — P1: Fix Middleware Whitelist (DESIGN-3 + SNEW-3)

**Problem:**

1. `/api/subscriptions/payment` is a dead entry — the actual endpoint is `/api/subscriptions/record-payment`
2. `/api/users/logout` and `/api/users/identity/logout` are missing — users with expired subscriptions can't log out
3. `/api/admin/impersonation` is missing — SuperAdmin impersonation exit is blocked for restricted users

**Impact:** Users with expired subscriptions cannot log out or exit impersonation.

- [x] **File:** `backend/Api/Middleware/SubscriptionStatusMiddleware.cs` — Lines 42-53

**BEFORE:**

```csharp
    // Whitelist: Endpoints that are always accessible regardless of subscription status
    private static readonly string[] WhitelistedPaths =
    [
        "/api/subscriptions/payment",
        "/api/users/identity/login",
        "/api/users/identity/refresh",
        "/api/users/register",
        "/api/users/profile", // User profile - needed for app initialization
        "/swagger/",
    ];
```

**AFTER:**

```csharp
    // Whitelist: Endpoints that are always accessible regardless of subscription status
    private static readonly string[] WhitelistedPaths =
    [
        "/api/subscriptions/record-payment",
        "/api/users/identity/login",
        "/api/users/identity/refresh",
        "/api/users/register",
        "/api/users/profile",
        "/api/users/logout",
        "/api/users/identity/logout",
        "/api/admin/impersonation",
        "/swagger/",
    ];
```

**Commit message:** `fix(middleware): fix dead whitelist entry and add logout/impersonation paths (#DESIGN-3, #SNEW-3)`

---

## Commit 6 — P1: Fix Currency Symbol in subscription-view.html (CODEX-6)

**Problem:** The subscription-view payment form uses `currency="USD"` and `$` signs. KuyumSmart is a Turkish SaaS — all subscription prices are in TRY (₺).

**Impact:** Wrong currency symbol shown to Turkish users.

- [ ] **File:** `angular/src/app/features/admin/subscription/subscription-view/subscription-view.html`

### Step 6a: Fix InputNumber currency (line 269)

**BEFORE:**

```html
                    <p-inputnumber
                      id="amount"
                      formControlName="amount"
                      mode="currency"
                      currency="USD"
                      locale="en-US"
```

**AFTER:**

```html
                    <p-inputnumber
                      id="amount"
                      formControlName="amount"
                      mode="currency"
                      currency="TRY"
                      locale="tr-TR"
```

### Step 6b: Fix payment history table `$` prefix (line 192)

**BEFORE:**

```html
<td>${{ payment.amount | number: '1.2-2' }}</td>
```

**AFTER:**

```html
<td>{{ payment.amount | number: '1.2-2' }} ₺</td>
```

### Step 6c: Fix period history table `$` suffix (line 236)

**BEFORE:**

```html
: (period.amount | number: '1.2-2') + ' $'
```

**AFTER:**

```html
: (period.amount | number: '1.2-2') + ' ₺'
```

**Commit message:** `fix(subscription-view): replace USD with TRY currency (#CODEX-6)`

---

## Commit 7 — P1: Fix Tenant ID in payment.ts (CODEX-5)

**Problem:** `payment.ts` uses `user?.id` (userId) as the tenant identifier in bank transfer instructions. `UserProfileDto.id` is the **user ID**, not the **tenant ID**. They have separate fields: `id` (user) and `tenantId` (tenant).

**Impact:** Bank reconciliation shows wrong identifier. Transfer receipts reference userId instead of tenantId.

- [x] **File:** `angular/src/app/features/admin/subscription/payment/payment.ts` — Lines 47-50

**BEFORE:**

```typescript
    recipientDescription: () => {
      const user = this.sessionStore.user();
      const tenantId = user?.id ?? 0; // User.Id is the tenant identifier
      return this.t('paymentPage.recipientDesc', { id: tenantId });
    },
```

**AFTER:**

```typescript
    recipientDescription: () => {
      const user = this.sessionStore.user();
      const tenantId = user?.tenantId ?? 0;
      return this.t('paymentPage.recipientDesc', { id: tenantId });
    },
```

Also fix the rxResource stream (lines 67-70):

**BEFORE:**

```typescript
    stream: () => {
      const user = this.sessionStore.user();
      const tenantId = user?.id ?? 0;
      return this.apiClient.getSubscriptionByTenant(tenantId);
    },
```

**AFTER:**

```typescript
    stream: () => {
      const user = this.sessionStore.user();
      const tenantId = user?.tenantId ?? 0;
      return this.apiClient.getSubscriptionByTenant(tenantId);
    },
```

**Commit message:** `fix(payment): use tenantId instead of userId for bank reference (#CODEX-5)`

---

## Commit 8 — ~~P2: Remove Duplicate SubscriptionPeriods.Add (BUG-1)~~ **RESOLVED in Commit 1**

> **Merged into Commit 1.** The entire `RecordPaymentCommand` was restructured as part of the FK flip (1-to-many) and supplementary payment support. The duplicate `Add` call no longer exists — the code now has separate paths for `PeriodCount > 0` (standard payment) and `PeriodCount == 0` (supplementary payment), each with a single `Add` call.

- [x] Resolved

---

## Commit 9 — P2: Add BankTransfer TransactionReference Validation (CQ-2)

**Problem:** When `PaymentMethod == BankTransfer`, the `TransactionReference` field should be required (it's the bank receipt/dekont number needed for reconciliation). Currently it's only constrained to `MaximumLength(100)` when not null.

**Impact:** BankTransfer payments can be recorded without any receipt reference, breaking audit trail.

- [x] **File:** `backend/Application/Subscriptions/RecordPayment/RecordPaymentCommandValidator.cs` — Lines 29-30

**BEFORE:**

```csharp
        RuleFor(x => x.TransactionReference).MaximumLength(100).When(x => x.TransactionReference is not null);
```

**AFTER:**

```csharp
        RuleFor(x => x.TransactionReference)
            .NotEmpty()
            .WithMessage(localizer["Validation.Payment.TransactionReference.Required"])
            .When(x => x.PaymentMethod == PaymentMethod.BankTransfer);

        RuleFor(x => x.TransactionReference)
            .MaximumLength(100)
            .When(x => x.TransactionReference is not null);
```

> **Note:** Add localization key `Validation.Payment.TransactionReference.Required` to `AppTranslations.tr.json`, `AppTranslations.en.json`, and `AppTranslations.de.json`:
>
> - TR: `"Havale/EFT ödemelerinde işlem referansı (dekont no) zorunludur."`
> - EN: `"Transaction reference is required for bank transfer payments."`
> - DE: `"Transaktionsreferenz ist für Banküberweisungen erforderlich."`

**Commit message:** `feat(subscriptions): require TransactionReference for BankTransfer payments (#CQ-2)`

---

## Commit 10 — P2: Add Duplicate Payment Check by TransactionReference (CODEX-7)

**Problem:** No idempotency guard for payment recording. If the same `TransactionReference` (bank receipt number) is submitted twice (double-click, network retry), two payments are recorded for the same receipt.

**Impact:** Financial duplicate risk — double billing for a single bank transfer.

- [x] **File:** `backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs`

Add duplicate check **after** subscription lookup, **before** period creation (after line 54):

**BEFORE (lines 50-56):**

```csharp
        if (subscription is null)
        {
            return Result.Failure<int>(SubscriptionErrors.NotFound);
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().Date);
```

**AFTER:**

```csharp
        if (subscription is null)
        {
            return Result.Failure<int>(SubscriptionErrors.NotFound);
        }

        // Idempotency: Prevent duplicate payment for the same bank receipt
        if (!string.IsNullOrWhiteSpace(request.TransactionReference))
        {
            var duplicateExists = await dbContext
                .Payments.AnyAsync(
                    p => p.TenantId == request.TenantId && p.TransactionReference == request.TransactionReference,
                    cancellationToken
                );

            if (duplicateExists)
            {
                return Result.Failure<int>(SubscriptionErrors.DuplicateTransactionReference);
            }
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().Date);
```

Also add the new error definition:

- [x] **File:** `backend/Domain/Subscriptions/SubscriptionErrors.cs` — After the `UpdateNoChange` error definition

**ADD:**

```csharp
    // Payment errors
    public static readonly Error DuplicateTransactionReference = Error.Conflict(
        "Subscription.Payment.DuplicateReference",
        "Bu işlem referansıyla zaten bir ödeme kaydedilmiş. Aynı dekont numarası tekrar kullanılamaz."
    );
```

**Commit message:** `feat(subscriptions): add duplicate payment check by TransactionReference (#CODEX-7)`

---

## Commit 11 — P3: Remove Duplicate SubscriptionErrors Definitions (CQ-1)

**Problem:** `SubscriptionErrors.cs` has duplicate error definitions:

- `SubscriptionNotFound` (line 107) duplicates `NotFound` (line 111)
- `TenantAlreadyHasActiveSubscription` (line 26) duplicates `AlreadyHasActiveSubscription` (line 113)

**Impact:** Dead code confusion — developers may use either constant inconsistently.

- [x] **File:** `backend/Domain/Subscriptions/SubscriptionErrors.cs`

**First**, verify which constants are actually referenced:

| Constant                                                | Used By                                         |
| ------------------------------------------------------- | ----------------------------------------------- |
| `SubscriptionErrors.NotFound`                           | UpdateSubscriptionCommand, RecordPaymentCommand |
| `SubscriptionErrors.SubscriptionNotFound`               | NOT USED (dead)                                 |
| `SubscriptionErrors.AlreadyHasActiveSubscription`       | NOT USED (dead — if used, merge)                |
| `SubscriptionErrors.TenantAlreadyHasActiveSubscription` | NOT USED (dead — if used, merge)                |

**REMOVE these lines (104-118):**

```csharp
    public static readonly Error SubscriptionNotFound = Error.NotFound("Subscription.NotFound", "Abonelik bulunamadı.");

    public static readonly Error SubscriptionPeriodNotFound = Error.NotFound(
        "Subscription.Period.NotFound",
        "Abonelik dönemi bulunamadı."
    );

    // Additional quick access errors for command handlers
    public static readonly Error NotFound = Error.NotFound("Subscription.NotFound", "Abonelik bulunamadı.");

    public static readonly Error AlreadyHasActiveSubscription = Error.Conflict(
        "Subscription.AlreadyHasActiveSubscription",
        "Bu kiracının zaten aktif bir aboneliği var."
    );
```

**REPLACE WITH (single definitions):**

```csharp
    public static readonly Error NotFound = Error.NotFound("Subscription.NotFound", "Abonelik bulunamadı.");

    public static readonly Error PeriodNotFound = Error.NotFound(
        "Subscription.Period.NotFound",
        "Abonelik dönemi bulunamadı."
    );
```

> **Note:** After removing, search the codebase for `SubscriptionNotFound`, `SubscriptionPeriodNotFound`, and `AlreadyHasActiveSubscription`. Update any references to use `NotFound`, `PeriodNotFound`, and `TenantAlreadyHasActiveSubscription` respectively.

**Commit message:** `refactor(subscriptions): remove duplicate SubscriptionErrors definitions (#CQ-1)`

---

## Commit 12 — P3: Move SubscriptionStatusChangedEvent to Application Layer (SNEW-2)

**Problem:** `SubscriptionStatusChangedEvent` lives in `Domain/Subscriptions/` but implements `MediatR.INotification`, creating a Domain → MediatR dependency. Domain layer should have zero external dependencies.

**Impact:** Clean Architecture violation — Domain depends on infrastructure concern (MediatR).

- [ ] **Step 12a:** Create a domain-level marker interface

**NEW FILE:** `backend/Domain/Common/IDomainEvent.cs`

```csharp
namespace KuyumSmart.Domain.Common;

/// <summary>
/// Marker interface for domain events.
/// Application layer maps this to MediatR INotification.
/// </summary>
public interface IDomainEvent;
```

- [ ] **Step 12b:** Update the event to use domain interface

**File:** `backend/Domain/Subscriptions/SubscriptionStatusChangedEvent.cs`

**BEFORE:**

```csharp
using MediatR;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Event raised when subscription status changes (payment, upgrade, cancellation, etc.)
/// Used to invalidate subscription status cache
/// </summary>
public sealed record SubscriptionStatusChangedEvent(int TenantId) : INotification;
```

**AFTER:**

```csharp
namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Event raised when subscription status changes (payment, upgrade, cancellation, etc.)
/// Used to invalidate subscription status cache
/// </summary>
public sealed record SubscriptionStatusChangedEvent(int TenantId) : IDomainEvent;
```

- [ ] **Step 12c:** Create Application-layer MediatR adapter

**NEW FILE:** `backend/Application/Common/Events/DomainEventNotification.cs`

```csharp
namespace KuyumSmart.Application.Common.Events;

/// <summary>
/// Wraps a domain event as a MediatR notification.
/// Enables Domain events to flow through MediatR pipeline without Domain → MediatR coupling.
/// </summary>
public sealed record DomainEventNotification<T>(T DomainEvent) : INotification where T : IDomainEvent;
```

- [ ] **Step 12d:** Update all publishers to use the adapter

**All files that call `publisher.Publish(new SubscriptionStatusChangedEvent(...))`:**

- `RecordPaymentCommand.cs`
- `UpdateSubscriptionCommand.cs`
- Any other command handlers

**BEFORE:**

```csharp
await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), cancellationToken);
```

**AFTER:**

```csharp
await publisher.Publish(
    new DomainEventNotification<SubscriptionStatusChangedEvent>(
        new SubscriptionStatusChangedEvent(request.TenantId)),
    cancellationToken);
```

- [ ] **Step 12e:** Update the handler to unwrap the notification

**Search for the existing `INotificationHandler<SubscriptionStatusChangedEvent>` and update it.**

**BEFORE:**

```csharp
public sealed class InvalidateSubscriptionCacheHandler(
    ISubscriptionStatusService statusService
) : INotificationHandler<SubscriptionStatusChangedEvent>
{
    public async Task Handle(SubscriptionStatusChangedEvent notification, CancellationToken ct)
    {
        await statusService.InvalidateCacheAsync(notification.TenantId, ct);
    }
}
```

**AFTER:**

```csharp
public sealed class InvalidateSubscriptionCacheHandler(
    ISubscriptionStatusService statusService
) : INotificationHandler<DomainEventNotification<SubscriptionStatusChangedEvent>>
{
    public async Task Handle(DomainEventNotification<SubscriptionStatusChangedEvent> notification, CancellationToken ct)
    {
        await statusService.InvalidateCacheAsync(notification.DomainEvent.TenantId, ct);
    }
}
```

> **Alternative (Simpler):** If `IDomainEvent : INotification` is acceptable (pragmatic choice), just create `IDomainEvent` extending `INotification` and move the event to Application layer. No wrapper needed. This is the recommended approach for projects that already have MediatR as a core dependency.

**Commit message:** `refactor(subscriptions): decouple SubscriptionStatusChangedEvent from MediatR (#SNEW-2)`

---

## Commit 13 — P3: Remove DateTime.UtcNow Default from GetStatusSnapshot (GNEW-3)

**Problem:** `Subscription.GetStatusSnapshot()` has `DateOnly? referenceDate = null` with a fallback to `DateTime.UtcNow`. Domain entities should not reference system clock — it breaks testability and creates an implicit dependency.

**Impact:** Domain purity, testability.

- [x] **File:** `backend/Domain/Subscriptions/Subscription.cs` — Lines 59-61

**BEFORE:**

```csharp
    public SubscriptionStatusSnapshot GetStatusSnapshot(int suspensionBufferDays = 30, DateOnly? referenceDate = null)
    {
        DateOnly date = referenceDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
```

**AFTER:**

```csharp
    public SubscriptionStatusSnapshot GetStatusSnapshot(int suspensionBufferDays, DateOnly referenceDate)
    {
        DateOnly date = referenceDate;
```

Also update the XML doc param:

**BEFORE:**

```csharp
    /// <param name="referenceDate">The date to check (defaults to today).</param>
```

**AFTER:**

```csharp
    /// <param name="referenceDate">The date to check. Callers must provide an explicit date.</param>
```

- [x] **Update all callers** that rely on the default:

**File:** `backend/Infrastructure/Services/CachedSubscriptionStatusService.cs` — Line 107

This was already fixed in Commit 3 (Step 3d). Verify it passes an explicit date.

**File:** `backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs` — Line 72  
Already passes `now` explicitly: `subscription.GetStatusSnapshot(_suspensionPeriodDays, now)` ✅

**File:** `backend/Application/Admin/Dashboard/GetDashboardStatisticsQuery.cs` — Line 102  
Already passes `today` explicitly: `subscription.GetStatusSnapshot(_suspensionPeriodDays, today)` ✅

**File:** `backend/Application/Tenants/GetAll/GetAllTenantsQuery.cs` — Line 100  
Already passes `today` explicitly: `subscription.GetStatusSnapshot(_subscriptionOptions.SuspensionPeriodDays, today)` ✅

**Commit message:** `refactor(domain): remove DateTime.UtcNow default from GetStatusSnapshot (#GNEW-3)`

---

## Commit 14 — P3: Default SubscriptionStore to Loading State (CQ-4)

**Problem:** `SubscriptionStore` defaults to `Active` status and `Full` access level. Between page load and first API response, the UI briefly shows full access — a false positive that could flash-show restricted content before the real status arrives.

**Impact:** Brief flash of full access before subscription status is loaded.

- [x] **File:** `angular/src/app/core/state/subscription.store.ts` — Lines 22-27

**BEFORE:**

```typescript
  // Default to 'Active' as a temporary placeholder/loading state until the real
  // subscription status is loaded from the backend. This avoids a separate
  // "Unknown" state in the UI but means that, if the backend call fails or is
  // delayed, the UI may incorrectly appear as if the subscription is active.
  // If stricter correctness is required, introduce an explicit 'Unknown' or null
  // status instead of assuming 'Active'.
  readonly #status = signal<SubscriptionStatus>('Active');
  readonly #accessLevel = signal<AccessLevel>('Full');
```

**AFTER:**

```typescript
  // Default to Inactive/PaymentOnly as the safest loading state.
  // The real status is set on the first API response via HTTP interceptor.
  // Using restrictive defaults prevents a flash of full access before the
  // subscription status is loaded from the backend.
  readonly #status = signal<SubscriptionStatus>('Inactive');
  readonly #accessLevel = signal<AccessLevel>('PaymentOnly');
```

> **Why Inactive/PaymentOnly instead of null?** Using null would require adding `| null` to the signal types and null checks everywhere in computed signals and templates. Using `Inactive`/`PaymentOnly` as restrictive defaults is safer (deny by default) and requires no type changes.

**Commit message:** `fix(subscription-store): default to restrictive state instead of Active/Full (#CQ-4)`

---

## Commit 15 — P3: Fix Typo in Subscription Required Directive (CQ-5)

**Problem:** Turkish text contains "moddasınız" (double d) — correct spelling is "modasınız".

**Impact:** Grammar error visible to end users.

- [x] **File:** `angular/src/app/features/admin/subscription/subscription-required.directive.ts` — Line 60

**BEFORE:**

```typescript
      ? 'Aboneliğiniz askıya alındı. Salt okunur moddasınız.'
```

**AFTER:**

```typescript
      ? 'Aboneliğiniz askıya alındı. Salt okunur modasınız.'
```

**Commit message:** `fix(i18n): fix typo moddasınız → modasınız (#CQ-5)`

---

## Commit 16 — P4: Combine 3 COUNT Queries in SubscriptionLimitService (OBS-2)

**Problem:** `GetCurrentUsageAsync()` runs 3 sequential `CountAsync()` queries (users, products, stores) against separate tables. These could be combined or parallelized for better performance.

**Impact:** Minor latency reduction (~3 round-trips → 1).

- [x] **File:** `backend/Application/Common/Services/SubscriptionLimitService.cs` — Lines 92-97

> **SKIPPED:** `Task.WhenAll` is unsafe with EF Core `DbContext` (not thread-safe — throws "A second operation started before previous completed"). Plan's own recommendation: leave sequential. P4 — not a profiled bottleneck.

**BEFORE:**

```csharp
        // NOTE: Manual TenantId filters required - SuperAdmin bypasses global filter
        // NOTE: !IsDeleted filters NOT needed - global soft-delete filter handles this (except Users)
        var userCount = await dbContext.Users.CountAsync(u => u.TenantId == tenantId);
        var productCount = await dbContext.Products.CountAsync(p => p.TenantId == tenantId);
        var storeCount = await dbContext.Stores.CountAsync(s => s.TenantId == tenantId);

        return new UsageInfo(userCount, productCount, storeCount, limits);
```

**AFTER:**

```csharp
        // Parallel execution: 3 independent COUNT queries run concurrently
        // NOTE: Manual TenantId filters required - SuperAdmin bypasses global filter
        var userCountTask = dbContext.Users.CountAsync(u => u.TenantId == tenantId);
        var productCountTask = dbContext.Products.CountAsync(p => p.TenantId == tenantId);
        var storeCountTask = dbContext.Stores.CountAsync(s => s.TenantId == tenantId);

        await Task.WhenAll(userCountTask, productCountTask, storeCountTask);

        return new UsageInfo(userCountTask.Result, productCountTask.Result, storeCountTask.Result, limits);
```

> **⚠️ Important:** This requires a DbContext that supports concurrent queries. EF Core `DbContext` is NOT thread-safe — concurrent queries on the same context will throw. If `IApplicationDbContext` is a single scoped instance, keep the sequential approach or use `IDbContextFactory<ApplicationDbContext>` for parallel queries. **Verify before applying.**
>
> **Safer alternative** — keep sequential but combine into single SQL via raw query:
>
> ```csharp
> var counts = await dbContext.Database.SqlQuery<UsageCounts>(
>     $"""
>     SELECT
>         (SELECT COUNT(*) FROM Users WHERE TenantId = {tenantId}) AS UserCount,
>         (SELECT COUNT(*) FROM Products WHERE TenantId = {tenantId} AND IsDeleted = 0) AS ProductCount,
>         (SELECT COUNT(*) FROM Stores WHERE TenantId = {tenantId} AND IsDeleted = 0) AS StoreCount
>     """).SingleAsync();
> ```
>
> This runs as a single round-trip. However, it bypasses EF Core's global query filters and needs manual `IsDeleted` handling.
>
> **Recommended:** Leave as sequential unless performance profiling shows this is a bottleneck. The 3 COUNT queries are fast and the current code is safe and clear.

**Commit message:** `perf(subscriptions): parallelize COUNT queries in GetCurrentUsageAsync (#OBS-2)`

---

## Commit 17 — P4: Remove Dead Error Definitions (SNEW-4)

**Problem:** `SubscriptionErrors.cs` contains error definitions for features that were removed or never implemented:

- Renewal errors (Renew feature was replaced by RecordPayment fair billing)
- ExtendGrace errors (not implemented as a command)
- Reactivation errors (reactivation creates new subscription, not reactivate old)

**Impact:** Dead code — confusing for developers, suggests features exist that don't.

- [x] **File:** `backend/Domain/Subscriptions/SubscriptionErrors.cs`

**Before removing**, verify each constant is unused by searching the codebase:

| Error                                | Search Pattern | Expected Result |
| ------------------------------------ | -------------- | --------------- |
| `CannotRenewCancelledSubscription`   | grep for usage | Unused          |
| `CannotRenewWithUnpaidPeriods`       | grep for usage | Unused          |
| `PeriodAlreadyExists`                | grep for usage | Unused          |
| `BillingCycleAlreadySet`             | grep for usage | Unused          |
| `CannotExtendGraceForActivePeriod`   | grep for usage | Unused          |
| `CannotExtendGraceForInactive`       | grep for usage | Unused          |
| `InvalidGraceExtensionDays`          | grep for usage | Unused          |
| `CannotReactivateActiveSubscription` | grep for usage | Unused          |

**REMOVE these blocks (lines 51-103):**

```csharp
    // Renewal errors
    public static readonly Error CannotRenewCancelledSubscription = Error.Validation(
        "Subscription.Renew.Cancelled",
        "İptal edilmiş bir abonelik yenilenemez. Yeni bir abonelik oluşturun."
    );

    public static readonly Error CannotRenewWithUnpaidPeriods = Error.Validation(
        "Subscription.Renew.UnpaidPeriods",
        "Ödenmemiş dönemler varken abonelik yenilenemez. Önce ödeme kaydedin."
    );

    public static readonly Error PeriodAlreadyExists = Error.Conflict(
        "Subscription.Renew.PeriodExists",
        "Bu tarih aralığı için zaten bir fatura dönemi mevcut."
    );

    public static Error BillingCycleAlreadySet(BillingCycle billingCycle) =>
        Error.Validation(
            "Subscription.BillingCycle.AlreadySet",
            "Subscription is already set to {0} billing cycle.",
            billingCycle
        );

    // Cancellation errors
    ...

    // Grace extension errors
    public static readonly Error CannotExtendGraceForActivePeriod = Error.Validation(
        "Subscription.ExtendGrace.PeriodActive",
        "Abonelik hala aktifken ek süre (grace) uzatılamaz."
    );

    public static readonly Error CannotExtendGraceForInactive = Error.Validation(
        "Subscription.ExtendGrace.Inactive",
        "Pasif abonelik için ek süre (grace) uzatılamaz."
    );

    public static readonly Error InvalidGraceExtensionDays = Error.Validation(
        "Subscription.ExtendGrace.InvalidDays",
        "Ek süre (grace) uzatımı 1 ile 30 gün arasında olmalıdır."
    );

    // Reactivation errors
    public static readonly Error CannotReactivateActiveSubscription = Error.Validation(
        "Subscription.Reactivate.AlreadyActive",
        "Abonelik zaten aktif."
    );
```

> **Keep the Cancellation errors** (`AlreadyCancelled`, `CannotCancelInactiveSubscription`) — these are used by the cancel subscription flow.

**Commit message:** `chore(subscriptions): remove dead error definitions for unimplemented features (#SNEW-4)`

---

## Summary

| Commit | Priority | IDs              | Description                                            | Files Changed      |
| ------ | -------- | ---------------- | ------------------------------------------------------ | ------------------ |
| 1      | P0       | BUG-2            | Fix PeriodIncludeStrategy in UpdateSubscriptionCommand | 1                  |
| 2      | P0       | SNEW-1           | Remove .When(default) validator bypass                 | 1                  |
| 3      | P0       | DESIGN-2         | Midnight-boundary cache TTL                            | 1                  |
| 4      | P1       | DESIGN-1         | Handle null CurrentPeriod gracefully                   | 1                  |
| 5      | P1       | DESIGN-3, SNEW-3 | Fix middleware whitelist                               | 1                  |
| 6      | P1       | CODEX-6          | Fix currency USD → TRY                                 | 1                  |
| 7      | P1       | CODEX-5          | Fix userId → tenantId in payment.ts                    | 1                  |
| 8      | P2       | BUG-1            | Remove duplicate Add call                              | 1                  |
| 9      | P2       | CQ-2             | BankTransfer TransactionReference validation           | 1 + 3 locale files |
| 10     | P2       | CODEX-7          | Duplicate payment check                                | 2                  |
| 11     | P3       | CQ-1             | Remove duplicate error definitions                     | 1                  |
| 12     | P3       | SNEW-2           | Move event from Domain to Application                  | 4-5                |
| 13     | P3       | GNEW-3           | Remove DateTime.UtcNow default                         | 1                  |
| 14     | P3       | CQ-4             | Default store to Loading state                         | 1                  |
| 15     | P3       | CQ-5             | Fix typo moddasınız → modasınız                        | 1                  |
| 16     | P4       | OBS-2            | Parallelize COUNT queries                              | 1                  |
| 17     | P4       | SNEW-4           | Remove dead error definitions                          | 1                  |

**Total: 17 commits, ~25 file touches**

### Recommended Commit Order

1. **First:** Commits 1-3 (P0 — critical fixes)
2. **Then:** Commits 4-7 (P1 — important correctness)
3. **Then:** Commits 8-10 (P2 — quality improvements)
4. **Finally:** Commits 11-17 (P3/P4 — cleanup and polish)

Each commit is independently testable and can be reviewed separately. P0 fixes should be deployed immediately; P3/P4 can wait for a future sprint.
