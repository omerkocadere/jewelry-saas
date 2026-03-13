# Subscription & Billing System

Production-ready subscription system with feature gating, grace periods, and multi-tier access control.

## 🚀 Fair Billing v2.0 - CURRENT IMPLEMENTATION

**Status:** ✅ **PRODUCTION-READY** (Implemented January 2025)

Modern SaaS billing pattern inspired by Stripe, Shopify, Chargebee, and GitHub pricing models.

### Core Principles

1. **Customer-First Fairness**: Never charge for service that wasn't available
2. **Transparent Gap Handling**: Suspended periods (read-only access) are forgiven
3. **Multiplier Support**: 2-month, 3-month, yearly payments (PeriodCount parameter)
4. **No Manual Date Calculations**: System automatically handles all date logic
5. **Audit Trail**: All date adjustments are logged with reasoning

### Fair Billing Rules

| Scenario                       | Customer State                 | Fair Billing Action              | Reason                          |
| ------------------------------ | ------------------------------ | -------------------------------- | ------------------------------- |
| **New Customer First Payment** | Never paid before              | Start = TODAY                    | Service starts on payment date  |
| **Grace Period Payment**       | 1-7 days overdue (Full access) | Start = OldPeriodEnd + 1         | Continuity - charge grace days  |
| **After Grace Expired**        | >7 days (Suspended/Inactive)   | Start = TODAY                    | New billing cycle - fresh start |
| **All Periods Paid (Renewal)** | Long gap, reactivation         | Create NEW period, Start = TODAY | Auto-renewal after gap          |

**CRITICAL**:

1. Grace period bittiği anda billing cycle sona erer. Sonraki her ödeme YENİ period başlatır.
2. **Tüm period'lar ödenmişse (1 sene sonra gelen müşteri), YENİ period otomatik oluşturulur.**

**Why not forgive Suspended period?**

- Suspended = Read-only access (customer IS using the system)
- If we forgive 30 days of Suspended, customer gets FREE read-only usage
- **SUİSTİMALE AÇIK**: Customer can delay payment intentionally, use read-only for months, then pay for 1 month

**Correct Approach**:

- Grace içinde (1-7 gün) → Continuity (charge grace days - customer had FULL access)
- Grace sonrası (>7 gün) → Fresh start (new period from TODAY - old billing cycle ended)
- **Tüm period'lar ödenmişse → AUTO-CREATE new period from TODAY (handles renewal/reactivation)**

### Multiplier Support

- **PeriodCount**: 1 = 1 month/year, 2 = 2 months/years, 3 = 3 months/years, 12 = yearly
- **Formula**: `PeriodEnd = PeriodStart + (BillingCycle months * PeriodCount)`
- **Example**: Monthly plan, 3-month payment → Start + (1 \* 3) = 3 months coverage
- **Yearly discount**: Applied automatically for BillingCycle=Yearly

### Implementation Details

```csharp
// RecordPaymentCommand signature
public record RecordPaymentCommand(
    int TenantId,
    decimal Amount,
    int PeriodCount,  // Multiplier support: 1-36 for monthly, 1-3 for yearly
    PaymentMethod PaymentMethod,
    string? TransactionReference = null,
    string? Notes = null
) : ICommand<int>;

// Fair billing date calculation (PRODUCTION IMPLEMENTATION - Jan 2026)
// Strategy: Check last PAID period, not target period
var lastPaidPeriod = subscription.Periods
    .Where(p => p.Payments.Count > 0)
    .OrderByDescending(p => p.PeriodEnd)
    .FirstOrDefault();

DateOnly periodStart;

if (lastPaidPeriod is null)
{
    // New customer first payment → Start from today
    periodStart = today;
}
else
{
    // Check gap duration from last paid period's grace end
    var daysSinceLastEnd = today.DayNumber - lastPaidPeriod.GracePeriodEnd.DayNumber;
    var graceDays = _options.GracePeriodDays; // 7

    if (daysSinceLastEnd <= graceDays)
    {
        // Renewal: Within grace → Continuity from last period end
        periodStart = lastPaidPeriod.PeriodEnd.AddDays(1);
    }
    else
    {
        // Reactivation: After grace → Fresh start from today
        periodStart = today;
    }
}

// Calculate end date with multiplier support
var totalMonths = subscription.BillingCycle == BillingCycle.Monthly
    ? request.PeriodCount
    : request.PeriodCount * 12;

var periodEnd = periodStart.AddMonths(totalMonths).AddDays(-1);
var gracePeriodEnd = periodEnd.AddDays(_options.GracePeriodDays);
```

### Edge Cases Handled

1. **Trial → PaymentOnly → 2-Month Payment**
   - Trial period created with IsTrial=true, Amount=0, no payments
   - Non-trial period created with Amount>0, no payments → PaymentOnly access
   - 2-month payment recorded → Fair billing adjusts start date, calculates end = Start + 2 months

2. **Suspended Gap of 45 Days** ❌ **REMOVED - SUİSTİMALE AÇIK**
   - **Why removed?** Forgiving suspended period allows FREE read-only usage
   - Customer can intentionally delay payment for months while using read-only features
   - Correct behavior: Grace expired (>7 days) = new billing cycle = fresh start

3. **Grace Period Payment (Day 5 of 7)**
   - Period ended Jan 31st, grace until Feb 7th
   - Payment made Feb 5th
   - Fair billing: Start = Feb 1st (continuity maintained)
   - PeriodEnd = Feb 28th (customer charged for grace days - they used the service)

### Middleware Integration

**PaymentOnly Access Level** is automatically triggered when:

- Subscription exists
- Current period has no payments (Payments.Count == 0)
- Period is not trial (IsTrial=false)

`SubscriptionStatusMiddleware` enforces:

- Active → Full access
- Overdue → Full access + warning banner
- Suspended → Read-only access
- Inactive (PaymentOnly) → Payment page only (402 Payment Required)

### Migration from v1.0

v1.0 (Simple Payment Linking):

- ❌ Manual SuperAdmin date calculations
- ❌ No gap handling
- ❌ No multiplier support
- ❌ Rigid period dates

v2.0 (Fair Billing):

- ✅ Automatic date adjustments with audit logs
- ✅ Gap forgiveness (suspended periods)
- ✅ Multiplier support (2-3 month, yearly)
- ✅ Customer-first fairness rules

---

## Goal

Create a **production-ready** subscription system that:

- Works with manual payments (SuperAdmin records)
- Handles grace periods correctly
- Computes status from dates (never stored)
- **Restricts features based on subscription plan (Feature Gating)**
- **Handles inactive/suspended users gracefully (Soft Lock)**
- Gives SuperAdmin full control
- Easy to extend later (payment gateway, automation, etc.)

---

## Design Principles

1. **KISS** - Keep It Simple, Stupid
2. **Status = Computed** - Never stored, always calculated
3. **Audit Everything** - Nothing deleted, everything tracked
4. **SuperAdmin = Full Control** - Can override any rule
5. **Extensible** - Easy to add payment gateways later
6. **Soft Lock Over Hard Lock** - Never fully block users, always allow payment

---

## Architecture

### 🎯 "Tek Abonelik Prensibi"

**Mimari Karar**: Her tenant yaşamı boyunca **tam olarak 1** subscription'a sahiptir. Abonelik iptal edilse, bekletilse veya yeniden aktifleştirilebilse de tek subscription kaydı kullanılmaya devam eder. Durum her zaman periyodlardan hesaplanır.

**Database Constraint:**

EF Core `HasIndex(s => s.TenantId).IsUnique()` enforces a unique constraint on `Subscriptions(TenantId)`. The constraint name is auto-generated by the provider and is not referenced in application code.

**Why Single Subscription?**

- ✅ Simplicity: Tüm ödemeler ve periyodlar her zaman aynı subscription'a bağlı
- ✅ No EndedAt: Durum tamamen periyotlardan hesaplanır — hard-close alanı gerekmez
- ✅ Query simplicity: `WHERE TenantId = @id` — filter yok
- ✅ "Pay-to-reactivate": Yeni periyot ödemesi geldiğinde subscription otomatik aktif olur
- ✅ Churn/reactivation dates are tracked via period history, not subscription rows

**Reactivation Example:**

```
Tenant #50 has exactly ONE subscription (forever):
  Subscription #101: StartedAt=2024-01-01
    Period 1: 2024-01-01 → 2024-06-15 (paid, expired)
    Period 2: 2026-01-20 → 2026-02-20 (paid, TODAY → Active)
```

### Entity Model

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                              TENANT                                          │
├─────────────────────────────────────────────────────────────────────────────┤
│  Subscriptions    ICollection<Subscription>  (1:1 — one per tenant, ever)   │
│                                                                              │
│  Each tenant has EXACTLY ONE subscription for its entire lifetime.          │
│  Enforced by: Unique constraint on Subscriptions(TenantId) — auto-named     │
└─────────────────────────────────────────────────────────────────────────────┘
                                    │
                                    │ 1:1 (lifetime, never replaced)
                                    ▼
┌─────────────────────────────────────────────────────────────────────────────┐
│                           SUBSCRIPTION                                       │
├─────────────────────────────────────────────────────────────────────────────┤
│  Id                        int (PK)                                         │
│  TenantId                  int (FK, UNIQUE — one per tenant forever)        │
│  Plan                      SubscriptionPlan (Basic/Pro/Enterprise)          │
│  BillingCycle              BillingCycle (Monthly/Yearly)                    │
│  StartedAt                 DateOnly                                         │
│  CancelAtPeriodEnd         bool — clean cancellation flag; when true and    │
│                            today > PeriodEnd, status jumps directly to       │
│                            Inactive/PaymentOnly — skips grace/suspended      │
│  CancellationReason        string? (max 500)                                │
│  --- Audit Fields (inherited) ---                                           │
│                                                                              │
│  Status is ALWAYS computed from periods — never stored, never hard-closed.  │
│  Reactivation = record a new payment → new period → status becomes Active.  │
│                                                                              │
│  Query Pattern: WHERE TenantId = @id (no EndedAt filter, unique index)     │
└─────────────────────────────────────────────────────────────────────────────┘
                                    │
                                    │ 1:N
                                    ▼
┌─────────────────────────────────────────────────────────────────────────────┐
│                        SUBSCRIPTION_PERIOD                                   │
├─────────────────────────────────────────────────────────────────────────────┤
│  Id                        int (PK)                                         │
│  SubscriptionId            int (FK)                                         │
│  PeriodStart               DateOnly                                         │
│  PeriodEnd                 DateOnly                                         │
│  GracePeriodEnd            DateOnly                                         │
│  Amount                    decimal (18,2)                                   │
│  PlanSnapshot              SubscriptionPlan (immutable — set at creation)   │
│  IsTrial                   bool                                             │
│  Payments                  IReadOnlyCollection<Payment> (1:N navigation)    │
│  --- Audit Fields (inherited) ---                                           │
│                                                                              │
│  CRITICAL: Payments collection rules                                        │
│  - Empty:  Unpaid period (IsTrial=false) → PaymentOnly access              │
│           OR Trial period (IsTrial=true) → Valid without payment            │
│  - Any():  Paid period → Active/Overdue/Suspended based on dates           │
│                                                                              │
│  PlanSnapshot is IMMUTABLE — set once by CreatePeriodForPayment.            │
│  UpdateSubscriptionCommand does NOT touch existing periods.                 │
└─────────────────────────────────────────────────────────────────────────────┘
                                    │
                                    │ 1:N (one period can have multiple payments)
                                    ▼
┌─────────────────────────────────────────────────────────────────────────────┐
│                              PAYMENT                                         │
├─────────────────────────────────────────────────────────────────────────────┤
│  Id                        int (PK)                                         │
│  TenantId                  int (FK)                                         │
│  SubscriptionPeriodId      int? (FK → SubscriptionPeriod)                   │
│  Amount                    decimal (18,2)                                   │
│  PaidAt                    DateTimeOffset                                   │
│  PaymentMethod             PaymentMethod (Manual/BankTransfer/CreditCard)   │
│  TransactionReference      string? (bank dekont no, vb.)                    │
│  InvoiceUrl                string?                                          │
│  Notes                     string?                                          │
│  Period                    SubscriptionPeriod? (navigation, many-to-one)    │
│  --- Audit Fields (inherited) ---                                           │
│                                                                              │
│  CRITICAL: Many-to-One Relationship with SubscriptionPeriod                 │
│  - Multiple payments can link to one period (primary + supplementary)       │
│  - Multi-month payments: Period duration extends (PeriodCount parameter)    │
│    Example: 3-month payment → Single period with 3-month duration           │
│  - Supplementary (PeriodCount=0): Links to latest existing period           │
│  - FK is on Payment side (SubscriptionPeriodId)                             │
│  - OnDelete: SetNull (payment becomes unlinked if period deleted)           │
└─────────────────────────────────────────────────────────────────────────────┘
```

---

## Enums

```csharp
// SubscriptionPlan.cs (move from Tenants folder)
public enum SubscriptionPlan
{
    Basic = 1,
    Pro = 2,
    Enterprise = 3
}

// BillingCycle.cs (NEW)
public enum BillingCycle
{
    Monthly = 1,
    Yearly = 12
}

// SubscriptionStatus.cs (COMPUTED - never stored)
public enum SubscriptionStatus
{
    Active,     // now <= PeriodEnd
    Overdue,    // PeriodEnd < now <= GracePeriodEnd               (only when CancelAtPeriodEnd=false)
    Suspended,  // GracePeriodEnd < now <= GracePeriodEnd + 30d    (only when CancelAtPeriodEnd=false)
    Inactive    // now > GracePeriodEnd + 30 days (no valid period coverage)
}

// PaymentMethod.cs (NEW)
public enum PaymentMethod
{
    Manual = 0,         // SuperAdmin girişi
    BankTransfer = 1,   // Havale/EFT
    CreditCard = 2      // Kredi kartı (manuel giriş)
}

// AccessLevel.cs (NEW - for feature gating)
public enum AccessLevel
{
    Full,           // Active subscription - all features available
    ReadOnly,       // Suspended - can view data, can't modify
    PaymentOnly     // Inactive - can only access payment page
}
```

---

## Status Computation & Caching

### Subscription Status (Computed - Never Stored)

#### ⚠️ CRITICAL BUG FIX (Jan 2026): Load ALL Periods

**Problem:** EF query with `.Take(1)` only loads latest period by PeriodStart, causing incorrect status calculation.

```csharp
// ❌ WRONG - Only loads latest period (may not be the current one!)
.Include(s => s.Periods.OrderByDescending(p => p.PeriodStart).Take(1))

// Example:
// Today: 2026-01-11
// Period 33: 2026-01-11 → 2026-02-10 (paid, contains today) ← NOT LOADED
// Period 35: 2026-03-11 → 2026-05-10 (paid, future) ← LOADED (latest start)
// Result: IncludesDate(2026-01-11) fails → Status = Inactive ❌

// ✅ CORRECT - Load ALL periods, filter in memory
.Include(s => s.Periods)

// Then use domain method:
var currentPeriod = subscription.Periods
    .FirstOrDefault(p => p.IncludesDate(today, suspensionBufferDays));
```

**Affected Files:**

- `GetSubscriptionByTenantQuery.cs`
- `GetAllTenantsQuery.cs` (ThenInclude)
- `CachedSubscriptionStatusService.cs`

**Why This Matters:**

- User pays for 3 periods (Jan-Feb, Feb-Mar, Mar-May)
- Today is Jan 11 (inside Period 33)
- Old query loaded Period 35 → User shown as Inactive despite having paid ❌
- New query loads all periods → Finds Period 33 containing today → Status = Active ✅

#### IDistributedCache Service

In-memory cache with Redis-ready interface for future scaling.

````csharp
// Infrastructure/Services/CachedSubscriptionStatusService.cs
public class CachedSubscriptionStatusService(
    IApplicationDbContext dbContext,
    IDistributedCache cache,
    IOptions<SubscriptionOptions> subscriptionOptions,
    TimeProvider timeProvider,
    ILogger<CachedSubscriptionStatusService> logger
) : ISubscriptionStatusService
{
    // Max cache duration: 24h — actual TTL is capped at time-until-midnight-UTC
    // to ensure date-boundary status transitions are picked up
    private static readonly TimeSpan MaxCacheDuration = TimeSpan.FromHours(24);

    public async Task<SubscriptionStatusInfo> GetStatusAsync(int tenantId, CancellationToken ct = default)
    {
        var cacheKey = $"sub_status_{tenantId}";
        var cachedBytes = await cache.GetAsync(cacheKey, ct);

        if (cachedBytes is not null)
        {
            return JsonSerializer.Deserialize<SubscriptionStatusInfo>(cachedBytes)!;
        }

        // ✅ CRITICAL: Load ALL periods
        var subscription = await dbContext.Subscriptions
            .Include(s => s.Periods)  // ← No Take(1)!
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

        var status = subscription?.GetStatusSnapshot(
            suspensionBufferDays: _suspensionPeriodDays,
            referenceDate: DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)
        ) ?? new SubscriptionStatusSnapshot(
            SubscriptionStatus.Inactive, AccessLevel.PaymentOnly, null, false, null
        );

        var bytes = JsonSerializer.SerializeToUtf8Bytes(result);
        await cache.SetAsync(cacheKey, bytes, new DistributedCacheEntryOptions
        {
            // Midnight-boundary TTL: expire at next midnight UTC so date-based
            // status transitions (Active→Overdue, Overdue→Suspended) are picked up
            AbsoluteExpirationRelativeToNow = ComputeCacheTtl()
        }, ct);

        return result;
    }

    public async Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default)
    {
        var cacheKey = $"sub_status_{tenantId}";
        await cache.RemoveAsync(cacheKey, ct);
        logger.LogInformation("Cache invalidated for tenant {TenantId}", tenantId);
    }
}

public record SubscriptionStatusInfo(
    SubscriptionStatus Status,
    AccessLevel AccessLevel,
    SubscriptionPlan? Plan
);

**Development (in-memory):** `AddDistributedMemoryCache()`
**Production (Redis):** `AddStackExchangeRedisCache(options => ...)` - No code changes required!

**Cache TTL Strategy (Midnight-Boundary):**
- TTL = `Math.Min(24h, timeUntilMidnightUTC)` — ensures cache expires at midnight when status transitions occur
- Primary invalidation is event-driven via `SubscriptionStatusChangedEvent`
- Midnight-boundary TTL is a safety net for date-based transitions (Active → Overdue, Overdue → Suspended)
- Uses `TimeProvider` for testability (no `DateTime.UtcNow` in production code)

#### Event-Driven Cache Invalidation

```csharp
// Application/Subscriptions/Events/SubscriptionStatusChangedEvent.cs
public record SubscriptionStatusChangedEvent(int TenantId) : INotification;

// Invalidation handler
public class InvalidateSubscriptionCacheHandler(
    ISubscriptionStatusService statusService
) : INotificationHandler<SubscriptionStatusChangedEvent>
{
    public async Task Handle(SubscriptionStatusChangedEvent notification, CancellationToken ct)
    {
        await statusService.InvalidateCacheAsync(notification.TenantId, ct);
    }
}

// RecordPaymentCommandHandler içinde
public async Task<Result<int>> Handle(RecordPaymentCommand request, CancellationToken ct)
{
    // PeriodCount > 0: Create payment + new period via CreatePeriodForPayment
    // PeriodCount = 0: Supplementary payment linked to latest existing period
    //   Example: Upgrade price difference recorded as supplementary

    if (request.PeriodCount > 0)
    {
        var newPeriod = subscription.CreatePeriodForPayment(...);
        payment.Period = newPeriod;  // FK from Payment side (many-to-one)
        dbContext.SubscriptionPeriods.Add(newPeriod);
    }
    else
    {
        // Supplementary payment — link to latest period, no new period
        var latestPeriod = subscription.Periods
            .OrderByDescending(p => p.PeriodStart).FirstOrDefault();
        if (latestPeriod is not null) payment.Period = latestPeriod;
        dbContext.Payments.Add(payment);
    }

    // Publish event to invalidate cache
    await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), ct);

    return Result.Success(payment.Id);
}
````

**Triggers:** Payment recorded, subscription upgraded, grace extended, cancelled, reactivated.

#### Middleware (Cache-First)

```csharp
// Api/Middleware/SubscriptionStatusMiddleware.cs
public class SubscriptionStatusMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ISubscriptionStatusService statusService)
    {
        // ... whitelist & SuperAdmin checks ...

        AccessLevel accessLevel;
        SubscriptionStatus status;

        // 1. Try JWT claims first (NO DB hit)
        if (!context.User.IsSubscriptionStatusExpired())
        {
            status = context.User.GetSubscriptionStatus();
            accessLevel = context.User.GetAccessLevel();
        }
        else
        {
            // 2. Fallback to cached service (potential DB hit, but cached)
            var tenantId = context.User.GetTenantId();
            if (!tenantId.HasValue)
            {
                await next(context);
                return;
            }

            var statusInfo = await statusService.GetStatusAsync(tenantId.Value);
            status = statusInfo.Status;
            accessLevel = statusInfo.AccessLevel;
        }

        // Add headers for frontend
        context.Response.Headers["X-Subscription-Status"] = status.ToString();
        context.Response.Headers["X-Access-Level"] = accessLevel.ToString();

        // ... blocking logic ...
    }
}
```

**Headers:** 4 core headers for subscription state communication:

- `X-Subscription-Status` - Active, Overdue, Suspended, Inactive
- `X-Access-Level` - Full, ReadOnly, PaymentOnly
- `X-Days-Remaining` - Days remaining until status changes (meaning depends on status: Active=period end, Overdue=grace end, Suspended=suspension end, Inactive=null). Always >= 0 when present.
- `X-Is-Trial` - true/false - Indicates if current period is a trial

**Performance:** ~0.05ms per request (in-memory cache), ~98% reduction vs DB queries.

---

## Feature Gating (Plan-Based Limits)

```csharp
// On Subscription entity — single source of truth for all status calculations
// referenceDate is required — callers must supply it (use timeProvider.GetUtcNow().UtcDateTime for DateOnly)
public SubscriptionStatusSnapshot GetStatusSnapshot(
    int suspensionBufferDays,
    DateOnly referenceDate)
{

    var currentPeriod = GetCurrentPeriod(suspensionBufferDays, date);
    if (currentPeriod is null)
        return new(SubscriptionStatus.Inactive, AccessLevel.PaymentOnly, null, false, null);

    // Non-trial unpaid periods = Inactive
    if (!currentPeriod.IsTrial && currentPeriod.Payments.Count == 0)
        return new(SubscriptionStatus.Inactive, AccessLevel.PaymentOnly, null, currentPeriod.IsTrial, currentPeriod);

    var status = date switch
    {
        _ when date <= currentPeriod.PeriodEnd => SubscriptionStatus.Active,
        _ when date <= currentPeriod.GracePeriodEnd => SubscriptionStatus.Overdue,
        _ when date <= currentPeriod.GracePeriodEnd.AddDays(suspensionBufferDays) => SubscriptionStatus.Suspended,
        _ => SubscriptionStatus.Inactive,
    };

    var accessLevel = status switch
    {
        SubscriptionStatus.Active or SubscriptionStatus.Overdue => AccessLevel.Full,
        SubscriptionStatus.Suspended => AccessLevel.ReadOnly,
        _ => AccessLevel.PaymentOnly,
    };

    int? daysRemaining = status switch
    {
        SubscriptionStatus.Active => currentPeriod.PeriodEnd.DayNumber - date.DayNumber,
        SubscriptionStatus.Overdue => currentPeriod.GracePeriodEnd.DayNumber - date.DayNumber,
        SubscriptionStatus.Suspended => currentPeriod.GracePeriodEnd.AddDays(suspensionBufferDays).DayNumber - date.DayNumber,
        _ => null,
    };

    return new(status, accessLevel, daysRemaining, currentPeriod.IsTrial, currentPeriod);
}
```

---

## User Experience (Access Levels)

### Access Levels by Status

```json
// appsettings.json
{
  "Subscription": {
    "DefaultTrialDays": 30,
    "DefaultGracePeriodDays": 7,
    "SuspensionPeriodDays": 30,
    "PlanLimits": {
      "Basic": {
        "MaxUsers": 1,
        "MaxStores": 1,
        "MaxProducts": 100,
        "Features": ["BasicReports"]
      },
      "Pro": {
        "MaxUsers": 5,
        "MaxStores": 3,
        "MaxProducts": 1000,
        "Features": ["BasicReports", "AdvancedReports", "BulkImport"]
      },
      "Enterprise": {
        "MaxUsers": -1,
        "MaxStores": -1,
        "MaxProducts": -1,
        "Features": ["BasicReports", "AdvancedReports", "BulkImport", "API", "WhiteLabel"]
      }
    }
  }
}
```

> `-1` = Unlimited

### Plan Limits Interface

```csharp
// Application/Common/Interfaces/ISubscriptionLimitService.cs
public interface ISubscriptionLimitService
{
    Task<PlanLimits> GetCurrentLimitsAsync(int tenantId, CancellationToken ct = default);
    Task<LimitCheckResult> CanAddUserAsync(int tenantId, CancellationToken ct = default);
    Task<LimitCheckResult> CanAddStoreAsync(int tenantId, CancellationToken ct = default);
    Task<LimitCheckResult> CanAddProductAsync(int tenantId, CancellationToken ct = default);
    Task<bool> HasFeatureAsync(int tenantId, string featureName, CancellationToken ct = default);
    Task<UsageInfo> GetCurrentUsageAsync(int tenantId, CancellationToken ct = default);
}

public record PlanLimits(
    int MaxUsers,      // -1 = unlimited
    int MaxStores,     // -1 = unlimited
    int MaxProducts,   // -1 = unlimited
    string[] Features
);

public record LimitCheckResult(
    bool IsAllowed,
    int CurrentCount,
    int MaxAllowed,    // -1 = unlimited
    string? Message    // "Limit aşıldı. Pro plana yükseltin."
);

public record UsageInfo(
    int UserCount,
    int StoreCount,
    int ProductCount,
    SubscriptionPlan CurrentPlan,
    PlanLimits Limits
);
```

### Command Handler Integration

```csharp
// ❌ YANLIŞ - Pipeline behavior (çok genel)
// ✅ DOĞRU - Explicit injection (net, test edilebilir)

// Application/Stores/Create/CreateStoreCommand.cs
public class CreateStoreCommandHandler(
    IApplicationDbContext dbContext,
    ISubscriptionLimitService limitService,  // 👈 Explicit injection
    ICurrentUser currentUser
) : ICommandHandler<CreateStoreCommand, int>
{
    public async Task<Result<int>> Handle(CreateStoreCommand request, CancellationToken ct)
    {
        var tenantId = currentUser.TenantId!.Value;

        // Check limit BEFORE creating
        var check = await limitService.CanAddStoreAsync(tenantId, ct);
        if (!check.IsAllowed)
        {
            return Result.Failure<int>(SubscriptionErrors.StoreLimitReached(
                check.CurrentCount, check.MaxAllowed));
        }

        // Continue with store creation...
    }
}
```

### Frontend Limit Display

```typescript
// API Response includes limits
interface UsageInfoDto {
  userCount: number;
  storeCount: number;
  productCount: number;
  currentPlan: SubscriptionPlan;
  limits: {
    maxUsers: number;     // -1 = unlimited
    maxStores: number;
    maxProducts: number;
    features: string[];
  };
}

// Component usage
@Component({...})
export class StoresPage {
  usage = signal<UsageInfoDto | null>(null);

  canAddStore = computed(() => {
    const u = this.usage();
    if (!u) return false;
    if (u.limits.maxStores === -1) return true; // unlimited
    return u.storeCount < u.limits.maxStores;
  });

  // Show progress bar: "2 / 3 mağaza kullanıldı"
  storeUsagePercent = computed(() => {
    const u = this.usage();
    if (!u || u.limits.maxStores === -1) return 0;
    return (u.storeCount / u.limits.maxStores) * 100;
  });
}
```

### Limit Error Responses

```csharp
// Domain/Subscriptions/SubscriptionErrors.cs
public static class SubscriptionErrors
{
    public static Error StoreLimitReached(int current, int max) => Error.Forbidden(
        "Subscription.Limit.Store",
        $"Mağaza limitine ulaşıldı ({current}/{max}). Daha fazla mağaza için planınızı yükseltin.");

    public static Error UserLimitReached(int current, int max) => Error.Forbidden(
        "Subscription.Limit.User",
        $"Kullanıcı limitine ulaşıldı ({current}/{max}). Daha fazla kullanıcı için planınızı yükseltin.");

    public static Error ProductLimitReached(int current, int max) => Error.Forbidden(
        "Subscription.Limit.Product",
        $"Ürün limitine ulaşıldı ({current}/{max}). Daha fazla ürün için planınızı yükseltin.");

    public static readonly Error FeatureNotAvailable = Error.Forbidden(
        "Subscription.Feature.NotAvailable",
        "Bu özellik mevcut planınızda bulunmuyor. Planınızı yükseltin.");
}
```

---

## 🆕 Inactive/Suspended User Experience

### Access Levels by Status

| Status        | Login | View Data      | Edit Data | Add New | Payment Page       |
| ------------- | ----- | -------------- | --------- | ------- | ------------------ |
| **Active**    | ✅    | ✅             | ✅        | ✅      | ✅                 |
| **Overdue**   | ✅    | ✅             | ✅        | ✅      | ✅ (banner göster) |
| **Suspended** | ✅    | ✅ (read-only) | ❌        | ❌      | ✅                 |
| **Inactive**  | ✅    | ❌             | ❌        | ❌      | ✅ (sadece bu)     |

### Timeline & Grace Periods

```
                    Grace (7 gün)           Suspension (30 gün)
    PeriodEnd ──────────────────────────────────────────────────────→ Full Block
        │                    │                        │                    │
   Active               Overdue                  Suspended            Inactive
   (full)              (full+banner)            (read-only)        (payment only)
```

**Early Warning:** Active subscriptions (including Trial) with ≤5 days show warning banner proactively.

**Trial Flow:**

```
Trial Start (30 gün)
    │
    ├─ Days 1-25: Status = Active, NO BANNER ✅
    ├─ Days 26-30: Status = Active, BANNER (≤5 days) 🔵
    │
Trial End
    │
    ├─ Grace (7 gün): Status = Overdue, BANNER 🟡
    │
Grace End
    │
    ├─ Suspension (30 gün): Status = Suspended, BANNER (read-only) 🔴
    │
Inactive
    └─ Status = Inactive, Payment-only 🚫
```

**Why Trial Uses Same Warning System?**

- ✅ Consistent UX - Paid ve Trial kullanıcılar aynı deneyimi yaşar
- ✅ No Special Code - Trial için özel logic gerekmez
- ✅ Early Warning - 5 gün önce uyarı, kullanıcı sürpriz olmaz
- ✅ Grace Period - Trial bitince hemen kapatmayız, 7 gün grace veririz

---

## Frontend Implementation

### HTTP Interceptor

Parses subscription headers from every API response and updates store state.

```csharp
// Api/Middleware/SubscriptionStatusMiddleware.cs
public class SubscriptionStatusMiddleware(RequestDelegate next)
{
    // Whitelist: Her zaman erişilebilir endpoint'ler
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

    public async Task InvokeAsync(HttpContext context, ISubscriptionStatusService statusService)
    {
        var path = context.Request.Path.Value?.ToLower() ?? "";

        // SuperAdmin bypass
        if (context.User.IsSuperAdmin())
        {
            await next(context);
            return;
        }

        // Whitelist check
        if (AllowedPaths.Any(p => path.StartsWith(p)))
        {
            await next(context);
            return;
        }

        // Get subscription status
        var statusDto = await statusService.GetStatusAsync(context.User.GetTenantId());
        var accessLevel = status.GetAccessLevel();

        // Add to response headers (frontend kullanır)
        context.Response.Headers["X-Subscription-Status"] = status.ToString();
        context.Response.Headers["X-Access-Level"] = accessLevel.ToString();

        switch (accessLevel)
        {
            case AccessLevel.PaymentOnly:
                // Inactive - sadece payment sayfasına erişebilir
                context.Response.StatusCode = 402; // Payment Required
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "Subscription.Inactive",
                    message = "Aboneliğiniz sona erdi. Devam etmek için ödeme yapın.",
                    redirectTo = "/subscription/payment"
                });
                return;

            case AccessLevel.ReadOnly:
                // Suspended - write işlemlerini engelle
                if (IsWriteOperation(context.Request.Method))
                {
                    context.Response.StatusCode = 403;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        error = "Subscription.Suspended",
                        message = "Aboneliğiniz askıya alındı. Değişiklik yapmak için ödeme yapın.",
                        redirectTo = "/subscription/payment"
                    });
                    return;
                }
                break;
        }

        await next(context);
    }

    private static bool IsWriteOperation(string method) =>
        method is "POST" or "PUT" or "PATCH" or "DELETE";
}
```

#### 2. Frontend HTTP Interceptor

**CRITICAL:** Subscription interceptor only parses headers. Error handling is in `api-error-handler-service.ts`.

```typescript
// core/interceptors/subscription-status.interceptor.ts
export const subscriptionStatusInterceptor: HttpInterceptorFn = (req, next) => {
  const subscriptionStore = inject(SubscriptionStore);

  return next(req).pipe(
    tap({
      // Parse headers from successful responses
      next: (event) => {
        if (event instanceof HttpResponse) {
          extractSubscriptionHeaders(event, subscriptionStore);
        }
      },
      // Parse headers from error responses too (middleware still sends them)
      error: (error: HttpErrorResponse) => {
        if (error instanceof HttpErrorResponse) {
          extractSubscriptionHeaders(error, subscriptionStore);
        }
      },
    }),
  );
};

function extractSubscriptionHeaders(response: HttpResponse<any> | HttpErrorResponse, store: SubscriptionStore): void {
  const status = response.headers.get("X-Subscription-Status");
  const accessLevel = response.headers.get("X-Access-Level");
  const daysUntilExpiry = response.headers.get("X-Days-Until-Expiry");

  if (status && accessLevel) {
    store.updateSubscriptionState(
      status as SubscriptionStatus,
      accessLevel as AccessLevel,
      daysUntilExpiry ? parseInt(daysUntilExpiry, 10) : null,
    );
  }
}
```

**Error Handling:** 402/403 errors are handled in `api-error-handler-service.ts`:

```typescript
// core/interceptors/error/api-error-handler-service.ts
case HttpStatusCode.PaymentRequired: // 402
  this.msg.error(detail, title); // Backend messages
  this.router.navigate(['/subscription/payment']);
  break;

case HttpStatusCode.Forbidden: // 403
  if (detail.toLowerCase().includes('abonelik') || detail.toLowerCase().includes('askı')) {
    this.msg.warn(detail, title); // Backend messages
  } else {
    showToast(title, detail);
  }
  break;
```

#### Subscription Store (Frontend State)

```typescript
// core/state/subscription.store.ts
@Injectable({ providedIn: "root" })
export class SubscriptionStore {
  // Default to restrictive state (Inactive/PaymentOnly) until first API response.
  // Prevents flash-of-full-access before real status is loaded.
  readonly #status = signal<SubscriptionStatus>("Inactive");
  readonly #accessLevel = signal<AccessLevel>("PaymentOnly");
  readonly #daysRemaining = signal<number | null>(null);
  readonly #isTrial = signal(false);

  // Computed signals
  readonly isReadOnly = computed(() => this.#accessLevel() === "ReadOnly");
  readonly isPaymentOnly = computed(() => this.#accessLevel() === "PaymentOnly");
  readonly canEdit = computed(() => this.#accessLevel() === "Full");

  // ... banner severity, message computed signals based on status + daysRemaining + isTrial
}
```

**Features:**

- Signal-based reactive state
- Restrictive defaults (deny-by-default until real status loaded)
- Computed properties for UI logic
- Backend error message priority (single source of truth)
- Early warning support (≤5 days before expiry)

#### Paid Until Date Display (Jan 2026)

**Problem:** User pays for 3 periods (Jan-May), but UI only shows current period end (Feb 10).

**Solution:** Compute latest paid period end date.

```typescript
// features/platform/subscriptions/subscription-management-dialog.ts
paidUntilDate = computed(() => {
  const sub = this.subscription();
  if (!sub?.periods?.length) return null;

  // Find ALL paid periods (has at least one payment linked)
  // Note: In the current DTO model, periods and payments are separate flat arrays.
  // Backend determines "paid" status via Payments.Count > 0 on the entity side.
  // Frontend uses IsTrial flag and period existence to determine paid status.
  const paidPeriods = sub.periods.filter((p) => !p.isTrial);
  if (paidPeriods.length === 0) return null;

  // Get LATEST end date from all paid periods
  const latestPeriod = paidPeriods.reduce((latest, current) => {
    const latestEnd = new Date(latest.periodEnd);
    const currentEnd = new Date(current.periodEnd);
    return currentEnd > latestEnd ? current : latest;
  });

  return latestPeriod.periodEnd; // "2026-05-10"
});
```

**Template:**

```html
@if (paidUntilDate()) {
<div class="p-4 bg-success-50 border border-success-200 rounded-lg">
  <div class="flex items-start gap-3">
    <i class="pi pi-check-circle text-success-600 text-xl"></i>
    <div class="flex-1">
      <div class="font-semibold text-success-900 mb-1">Ödeme Geçerlilik Süresi</div>
      <div class="text-success-700">
        Subscription <strong>{{ formatDate(paidUntilDate()!) }}</strong> tarihine kadar ödenmiştir.
      </div>
    </div>
  </div>
</div>
}

<h4 class="text-base font-semibold mb-3">Bugün İçinde Olduğumuz Dönem</h4>
<div class="grid grid-cols-2 gap-4">
  <div>
    <label>Başlangıç</label>
    <div>{{ formatDate(subscription()!.currentPeriod!.periodStart) }}</div>
  </div>
  <div>
    <label>Bitiş</label>
    <div>{{ formatDate(subscription()!.currentPeriod!.periodEnd) }}</div>
  </div>
</div>
```

**Result:**

- ✅ Current Period: 11.01 - 10.02 (today's active period)
- ✅ Paid Until: 10.05.2026 (user paid until this date)
- ✅ User sees full payment coverage, not just current period
  ? `Aboneliğiniz askıya alındı. Sadece görüntüleme yapabilirsiniz. ${days} gün içinde ödeme yapın.`
  : "Aboneliğiniz askıya alındı. Sadece görüntüleme yapabilirsiniz.";
  case "Inactive":
  return "Aboneliğiniz sona erdi. Devam etmek için ödeme yapın.";
  default:
  return "";
  }
  });

  // State setters
  setStatus(status: SubscriptionStatus): void {
  this.#status.set(status);
  }

  setAccessLevel(level: AccessLevel): void {
  this.#accessLevel.set(level);
  }

  setDaysUntilExpiry(days: number | null): void {
  this.#daysUntilExpiry.set(days);
  }

  // Bulk update (called by interceptor)
  updateSubscriptionState(status: SubscriptionStatus, accessLevel: AccessLevel, daysUntilExpiry: number | null): void {
  this.#status.set(status);
  this.#accessLevel.set(accessLevel);
  this.#daysUntilExpiry.set(daysUntilExpiry);
  }

  // Reset to default (on logout)
  reset(): void {
  this.#status.set("Active");
  this.#accessLevel.set("Full");
  this.#daysUntilExpiry.set(null);
  }
  }

````

**Features:**

- Signal-based reactive state
- Computed properties for UI logic
- Backend error message priority (single source of truth)
- Early warning support (≤7 days before expiry)

### Payment Banner Component

```typescript
// core/components/subscription-banner/subscription-banner.ts
@Component({
  selector: "app-subscription-banner",
  standalone: true,
  imports: [CommonModule, MessageModule, ButtonModule],
  template: `
    @if (store.showPaymentBanner()) {
    <p-message [severity]="store.bannerSeverity()" [text]="store.bannerMessage()" styleClass="w-full mb-0">
      <ng-template pTemplate="content">
        <div class="flex items-center justify-between w-full">
          <span>{{ store.bannerMessage() }}</span>
          <p-button label="Ödeme Yap" severity="contrast" size="small" (onClick)="goToPayment()"> </p-button>
        </div>
      </ng-template>
    </p-message>
    }
  `,
})
export class SubscriptionBanner {
  store = inject(SubscriptionStore);
  private router = inject(Router);

  goToPayment(): void {
    this.router.navigate(["/subscription/payment"]);
  }
}
````

#### 5. Navigation Menu Filtering (PaymentOnly Users)

**CRITICAL:** PaymentOnly users (Inactive status) should NOT see navigation menu.

```typescript
// shared/constants/menu-items.ts
export function getMenuItems(session: SessionStore, subscription: SubscriptionStore): NavMenuItem[] {
  // PaymentOnly users: Return empty menu (they should be at /subscription/payment anyway)
  if (subscription.isPaymentOnly()) {
    return [];
  }

  const items: NavMenuItem[] = [
    { label: "Ana Sayfa", icon: "pi pi-home", routerLink: "/home" },
    { label: "Ürünler", icon: "pi pi-box", routerLink: "/products" },
    // ...
  ];

  return items;
}
```

**Why this works:**

1. **Interceptor blocks API calls** → 402 error → redirect to /subscription/payment
2. **Menu filter hides navigation** → No menu items to click
3. **User stays on payment page** → Clean UX, no confusion

#### 6. Error Handling for Data Fetching (rxResource Pattern)

**Problem:** `rxResource` throws `ResourceValueError` when stream errors, breaking UI.

**Solution:** Use RxJS `catchError` to handle errors gracefully.

```typescript
// features/products/product-list.ts
import { catchError, of } from 'rxjs';

protected readonly usageResource = rxResource<UsageInfoDto, void>({
  stream: () => this.api.getSubscriptionUsage().pipe(
    catchError((error) => {
      console.warn('Failed to load usage info:', error);
      // Return null on error - UI will handle gracefully
      return of(null as any);
    })
  ),
});

// Computed usage values
readonly productUsage = computed(() => this.usageResource.value());
```

**In template:**

```html
@if (usageResource.value(); as usage) {
<app-usage-indicator [current]="usage.productCount" [max]="usage.limits.maxProducts" />
} @else if (usageResource.isLoading()) {
<p-skeleton />
} @else {
<!-- Error state - gracefully hidden -->
}
```

#### 7. UI Disabled State (Read-Only Mode)

```typescript
// Shared directive for disabling forms in read-only mode
@Directive({
  selector: '[appSubscriptionRequired]',
  standalone: true
})
export class SubscriptionRequiredDirective implements OnInit {
  private el = inject(ElementRef);
  private store = inject(SubscriptionStore);

  ngOnInit(): void {
    effect(() => {
      if (this.store.isReadOnly()) {
        this.el.nativeElement.disabled = true;
        this.el.nativeElement.classList.add('opacity-50', 'cursor-not-allowed');
        this.el.nativeElement.title = 'Aboneliğiniz askıda. Değişiklik yapamazsınız.';
      }
    });
  }
}

// Usage in templates
<button pButton label="Kaydet" appSubscriptionRequired (click)="save()"></button>
<input pInputText appSubscriptionRequired [(ngModel)]="name" />
```

#### 6. Payment Page (Always Accessible)

```typescript
// features/subscription/payment/payment.ts
@Component({
  selector: "app-subscription-payment",
  standalone: true,
  imports: [
    /* ... */
  ],
  templateUrl: "./payment.html",
})
export class SubscriptionPayment {
  subscription = signal<SubscriptionDetailDto | null>(null);

  // Bank details for manual payment
  bankDetails = {
    bankName: "Ziraat Bankası",
    iban: "TR00 0000 0000 0000 0000 0000 00",
    accountHolder: "KuyumSmart A.Ş.",
    description: "Tenant ID: {tenantId} - Abonelik Ödemesi",
  };

  // Instructions
  paymentInstructions = `
    1. Yukarıdaki banka hesabına ödeme yapın
    2. Açıklama kısmına Tenant ID'nizi yazın
    3. Dekont/makbuzu saklayın
    4. Ödemeniz 24 saat içinde aktif edilecektir
    
    Sorularınız için: destek@kuyumsmart.com
  `;
}
```

---

## Edge Cases

### 1. Trial Subscription

```
Day 0:  CreateSubscription(IsTrial=true)
        → Period #1: 1-30 Ocak, Amount=0, IsTrial=true, no payments

Day 30: Trial bitti → Status=Overdue

Day 35: RecordPayment(PeriodCount=1) çağrılırsa
        → NEW Period #2 created via CreatePeriodForPayment
        → Payment linked to Period #2 (many-to-one)
```

### 2. Paid Subscription (First Payment)

```
Day 0:  CreateSubscription(IsTrial=false)
        → Period created via CreatePeriodForPayment

Day 0:  RecordPayment(PeriodCount=1, Amount=299)
        → Period #1: 1-31 Ocak, PlanSnapshot=Basic
        → Payment linked to Period #1
        → ✅ DONE!

Day 31: Period #1 bitti → Status=Overdue

Renewal:
        → RecordPayment(PeriodCount=1, Amount=299)
        → Period #2 created, payment linked to Period #2
```

### 3. Grace İçi Ödeme

```
Period #1: 1-31 Ocak (Payments.Any() = true)
Grace: 1-7 Şubat

Day 5 Şubat: RecordPayment(PeriodCount=1, Amount=299)
             → Period #2 created: 1-28 Şubat (continuity maintained)
             → Payment linked to Period #2
             → ✅ DONE!
```

### 4. Supplementary Payment (Upgrade)

```
Period #1: 1-31 Ocak, PlanSnapshot=Basic (Payment P1: 299₺)
Day 15: UpdateSubscription(Plan=Pro) → Only subscription.Plan changes
Day 15: RecordPayment(PeriodCount=0, Amount=700)
        → Supplementary payment linked to Period #1
        → Period #1 now has 2 payments: P1 (299₺) + P2 (700₺)
        → No new period created
```

### 5. Multi-Period Payment & Supplementary

```
RecordPayment(PeriodCount=3, Amount=897)
→ Single Period: 1 Ocak - 31 Mart, PlanSnapshot=Basic
→ Payment (897₺) linked to this period

Later upgrade to Pro:
→ UpdateSubscription(Plan=Pro) — only subscription.Plan changes
→ RecordPayment(PeriodCount=0, Amount=2100) — supplementary payment
→ Supplementary payment linked to the same period
→ Period now has 2 payments: P1 (897₺ original) + P2 (2100₺ upgrade diff)
```

### 6. Anlık Plan Değişikliği (Upgrade/Downgrade)

### 6. Anlık Plan Değişikliği (Upgrade/Downgrade)

**Senaryo:** Müşteri aylık ödeme yapıyor, Plan upgrade istiyor.

```
Ocak: RecordPayment(PeriodCount=1, 299₺) → Period 1 (PlanSnapshot=Basic)

Ocak ortasında Pro'ya upgrade:
→ UpdateSubscription(Plan=Pro) — sadece subscription.Plan değişir
→ Period 1'in PlanSnapshot'ı DEĞİŞMEZ (Basic olarak kalır — tarihsel kayıt)
→ Feature gating hemen Pro limits kullanır (subscription.Plan = Pro)

Store owner fark ücretini kaydetmek isterse:
→ RecordPayment(PeriodCount=0, 700₺) — supplementary payment
→ Period 1'e ek ödeme olarak bağlanır

Sonraki ay ödeme:
→ RecordPayment(PeriodCount=1, 999₺) → Period 2 (PlanSnapshot=Pro)
→ Yeni dönem otomatik olarak güncel Plan'ı (Pro) alır
```

**CRITICAL:** PlanSnapshot is IMMUTABLE — set once by `CreatePeriodForPayment`. Past periods keep their original PlanSnapshot. Access control reads `subscription.Plan`, NOT PlanSnapshot.

**Why?**

- PlanSnapshot = Tarihsel kayıt (o period oluşturulurken aktif olan plan)
- subscription.Plan = Erişim kontrolü (anlık, CachedSubscriptionStatusService okur)
- Upgrade/downgrade anında subscription.Plan değişir → feature gating hemen etkili
- Ek ödeme farkı supplementary payment (PeriodCount=0) ile kaydedilir

### 6. Planlı İptal

**`CancelAtPeriodEnd = true` → Dönem bitince anında Inactive (grace/suspended atlanır)**

Bir tenant "artık kullanmayacağım" dediğinde `CancelAtPeriodEnd = true` set edilir.
O andan itibaren statü hesaplaması şu şekilde değişir:

```
CancelAtPeriodEnd = true

  today <= PeriodEnd  →  Active (tam erişim; kalan ücretli süre dolmadan kesmiyoruz)

  today  > PeriodEnd  →  Inactive / PaymentOnly  (ANINDA — grace ve suspended atlanır)
    → Terk eden kullanıcıya 60 günlük uyarı döngüsü gösterilmez
    → Müşteri deneyimi: ödeme yapmadım, zaten istemiyorum, sürpriz yok

  Yeni ödeme gelirse  →  CancelAtPeriodEnd otomatik false'a döner (pay-to-reactivate)
  Manuel geri alma    →  UndoCancellationCommand
```

**Nasıl çalışır (kod akışı):**

```
GetStatusSnapshot()
  Step 1: currentPeriod = null         → Inactive
  Step 2: unpaid non-trial             → Inactive
  Step 3: trial expired                → Inactive
  Step 4: CancelAtPeriodEnd + expired  → Inactive  ← yeni erken dönüş
  Step 5-8: normal Active/Overdue/Suspended/Inactive hesabı

ApplyStatusFilter (GetAllTenantsQuery)
  Overdue  filter: ... && !Subscription.CancelAtPeriodEnd
  Suspended filter: ... && !Subscription.CancelAtPeriodEnd
  Inactive  filter: CancelAtPeriodEnd short-circuit veya tüm pencereler dolmuş
```

**Edge case — Trial + CancelAtPeriodEnd:**
`GetStatusSnapshot` önce trial kontrolünü (step 3) yapar; step 4 yalnızca ücretli dönemler için
çalışır. İki senaryo da aynı Inactive sonucunu verir — çakışma yok.

### 11. Reactivation (Geri Dönen Müşteri)

**Senaryo:** 2024'te iptal eden müşteri, 2026'da geri geliyor.

```
Step 1: Tenant'ın mevcut subscription'ı zaten var
   GET /subscriptions?tenantId=50
   → Subscription #101 (StartedAt=2024-01-01) — Inactive (no current period)

Step 2: Yeni Ödeme Kaydet
   POST /subscriptions/{id}/payments
   {
     "amount": 299.00,
     "periodCount": 1
   }
   → pay-to-reactivate: new period created automatically
   → CancelAtPeriodEnd is reset to false
   → Same Subscription #101, new period

Step 3: Status
   Subscription #101 (2024):
     - Period 1: 2024-01-01 → 2024-06-15 (expired)
     - Period 2: 2026-01-20 → 2026-02-20 (TODAY → Active)
     - Status = Active ✓
     - Historical data preserved ✓
```

**CRITICAL Rules:**

- ✅ **HER ZAMAN**: Mevcut subscription'a yeni payment + period ekle
- ❌ **ASLA**: Aynı tenant için ikinci subscription oluşturma
- ✅ Tenant verisi ve geçmiş periyotlar korunur
- ✅ Fair billing kuralları uygulanır ("New Customer" or "All Paid" branch)

### 10. Period Oluşturma (Yeni Strateji)

**Problem:** Neden her payment'ta otomatik period oluşturuyoruz? Adam belki 1 ay kullanıp bırakacak!

**Çözüm: On-Demand Period Creation**

```
┌─────────────────────────────────────────────────────┐
│  Period sadece gerektiğinde oluşturulur             │
├─────────────────────────────────────────────────────┤
│  1. Manuel (SuperAdmin)                             │
│     → RenewSubscription command (future)            │
│     → SuperAdmin ihtiyaç olduğunda oluşturur        │
│                                                     │
│  2. Otomatik (Background Job - Future)              │
│     → Dönem bitiminden 5 gün önce                   │
│     → Auto-renewal job period oluşturur             │
└─────────────────────────────────────────────────────┘
```

**Avantajlar:**

- ✅ Kaynak tasarrufu (gereksiz period oluşmaz)
- ✅ Temiz database (sadece kullanılan period'lar)
- ✅ SuperAdmin kontrolü (esnek renewal)
- ✅ Basit kod (70 satır vs 150+ satır)

**RecordPayment artık sadece:**

1. Unpaid period bul (trial hariç)
2. Payment linkle
3. ❌ Yeni period oluşturma!

### 7. Trial

```
IsTrial = true, Amount = 0
→ 30 gün (default, config'den)
→ Trial bitince grace period başlar
→ Sonra suspension → inactive
```

### 8. Limit Upgrade

```
Basic (100 ürün) → Pro (1000 ürün)
→ Yeni limitler anında aktif
→ Mevcut ürünler korunur
```

### 9. Limit Downgrade (Grandfather Clause Pattern)

**Modern SaaS Standardı:** GitHub, Notion, Slack, Dropbox hepsi aynı pattern'ı kullanıyor.

```
Pro (1000 ürün limit, 500 mevcut) → Basic (100 ürün limit)

✅ YAPILACAKLAR:
   → Tüm 500 ürün KORUNUR (veri kaybı YOK)
   → 500 ürünü görüntüleyebilir
   → 500 ürünü düzenleyebilir
   → Ürün silebilir

❌ YAPILAMAYACAKLAR:
   → Yeni ürün eklenemez (500 > 100)
   → 100'ün altına düşene kadar ekleme bloklu

🚫 YAPILMAYACAKLAR:
   → Downgrade'i bloklama (kötü UX)
   → Otomatik veri silme (güven kaybı)
   → Kullanıcıyı veri silmeye zorlama
```

**Neden bu pattern?**

1. **Veri güvenliği:** Kullanıcı verisini asla silme
2. **Güven:** "Paranızı ödemezseniz verinizi sileriz" mesajı verme
3. **Upgrade incentive:** "Yeni ürün eklemek için Pro'ya geçin" doğal satış fırsatı
4. **Churn reduction:** Kullanıcı downgrade yapabildiğini bilirse daha rahat

**Implementation:**

```csharp
// CreateProductCommand handler
public async Task<Result<int>> Handle(CreateProductCommand request, CancellationToken ct)
{
    var check = await limitService.CanAddProductAsync(tenantId, ct);

    if (!check.IsAllowed)
    {
        // Over-limit durumunda özel mesaj
        var message = check.CurrentCount > check.MaxAllowed
            ? $"Limit aşımı: {check.CurrentCount} ürününüz var, limitiniz {check.MaxAllowed}. " +
              $"Yeni ürün eklemek için {check.CurrentCount - check.MaxAllowed + 1} ürün silin veya planınızı yükseltin."
            : $"Ürün limitine ulaşıldı ({check.CurrentCount}/{check.MaxAllowed}).";

        return Result.Failure<int>(SubscriptionErrors.ProductLimitReached(message));
    }

    // ... create product ...
}

// UpdateProductCommand handler - NO LIMIT CHECK!
public async Task<Result> Handle(UpdateProductCommand request, CancellationToken ct)
{
    // Mevcut ürünleri düzenleme her zaman serbest
    // Limit kontrolü YOK
    // ... update product ...
}
```

**Frontend UX:**

```typescript
// Downgrade öncesi uyarı modal
@Component({...})
export class DowngradeWarningDialog {
  // API'den gelen usage bilgisi
  currentUsage = {
    products: 500,
    stores: 3,
    users: 4
  };

  targetLimits = {
    products: 100,
    stores: 1,
    users: 1
  };

  // Over-limit olacak kaynakları hesapla
  overLimitResources = computed(() => {
    const issues = [];
    if (this.currentUsage.products > this.targetLimits.products) {
      issues.push({
        resource: 'Ürün',
        current: this.currentUsage.products,
        limit: this.targetLimits.products,
        excess: this.currentUsage.products - this.targetLimits.products
      });
    }
    // ... stores, users için aynısı
    return issues;
  });
}

// Template
<p-dialog header="Plan Değişikliği Uyarısı">
  <div class="space-y-4">
    <p class="text-lg">
      Basic plana geçerseniz mevcut verileriniz <strong>korunacaktır</strong>,
      ancak aşağıdaki limitler uygulanacaktır:
    </p>

    @for (issue of overLimitResources(); track issue.resource) {
      <p-message severity="warn">
        <strong>{{ issue.resource }}:</strong>
        {{ issue.current }} mevcut, limit {{ issue.limit }}.
        Yeni {{ issue.resource.toLowerCase() }} ekleyemezsiniz.
      </p-message>
    }

    <p class="text-sm text-gray-600">
      💡 İpucu: Mevcut verilerinizi düzenlemeye ve silmeye devam edebilirsiniz.
    </p>
  </div>

  <ng-template pTemplate="footer">
    <p-button label="Vazgeç" severity="secondary" (onClick)="cancel()" />
    <p-button label="Anlıyorum, Devam Et" severity="warn" (onClick)="confirm()" />
  </ng-template>
</p-dialog>
```

**Dashboard Banner (Over-limit durumunda):**

```html
@if (isOverLimit()) {
<p-message severity="info" styleClass="w-full mb-4">
  <div class="flex items-center justify-between">
    <span>
      📦 {{ overLimitInfo().excess }} fazla ürününüz var. Yeni ürün eklemek için planınızı yükseltin veya mevcut
      ürünleri silin.
    </span>
    <p-button label="Pro'ya Geç" size="small" (onClick)="upgrade()" />
  </div>
</p-message>
}
```

---

## 🔍 Query Patterns

The unique constraint on `Subscriptions(TenantId)` guarantees exactly one subscription per tenant. No `EndedAt` filter is needed.

`ForTenant(...)` is the canonical helper for tenant-scoped subscription queries.
`PeriodIncludeStrategy` intentionally has only two modes:

- `None` (default) — load only subscription-level fields
- `All` — load all periods and their payments

### ✅ DOĞRU Query Patterns

```csharp
// 1. Get Tenant Subscription (subscription-level fields only)
var subscription = await dbContext.Subscriptions
  .ForTenant(tenantId, PeriodIncludeStrategy.None)
    .SingleOrDefaultAsync();

// 2. Check Subscription Exists
var exists = await dbContext.Subscriptions
  .ForTenant(tenantId, PeriodIncludeStrategy.None)
    .AnyAsync();

// 3. Load full subscription detail / status-critical flows
var subscriptionWithPeriods = await dbContext.Subscriptions
  .ForTenant(tenantId, PeriodIncludeStrategy.All)
  .SingleOrDefaultAsync();

// 4. List All Subscriptions (Admin)
var allSubscriptions = await dbContext.Subscriptions
    .ToListAsync();
```

### ❌ YANLIŞ Query Patterns

```csharp
// WRONG: Deprecated helper name - does not exist anymore
dbContext.Subscriptions.WhereActiveTenant(tenantId, PeriodIncludeStrategy.None);

// WRONG: "latest only" period loading was removed - it can hide the current period
dbContext.Subscriptions
  .Include(s => s.Periods.OrderByDescending(p => p.PeriodStart).Take(1));

// WRONG: Never create a second subscription for the same tenant
dbContext.Subscriptions.Add(new Subscription { TenantId = existingTenantId, ... });
// ❌ Will fail with DbUpdateException (unique constraint violation on TenantId)
```

### Files with ForTenant (Implementation)

| File                                 | Purpose                                    |
| ------------------------------------ | ------------------------------------------ |
| `CreateSubscriptionCommand.cs`       | Prevent duplicate subscriptions            |
| `UpdateSubscriptionCommand.cs`       | Update plan/billing-cycle metadata only    |
| `GetUsageQuery.cs`                   | Read subscription metadata without periods |
| `RecordPaymentCommand.cs`            | Accept payment for tenant's subscription   |
| `CancelSubscriptionCommand.cs`       | Cancel tenant's subscription               |
| `UndoCancellationCommand.cs`         | Undo pending cancellation                  |
| `GetSubscriptionByTenantQuery.cs`    | Load full detail with periods/payments     |
| `CachedSubscriptionStatusService.cs` | Cache subscription status                  |

---

## Configuration

```json
// appsettings.json
{
  "Subscription": {
    "DefaultTrialDays": 30,
    "DefaultGracePeriodDays": 7,
    "SuspensionPeriodDays": 30,
    "PlanLimits": {
      "Basic": {
        "MaxUsers": 1,
        "MaxStores": 1,
        "MaxProducts": 100,
        "Features": ["BasicReports"]
      },
      "Pro": {
        "MaxUsers": 5,
        "MaxStores": 3,
        "MaxProducts": 1000,
        "Features": ["BasicReports", "AdvancedReports", "BulkImport"]
      },
      "Enterprise": {
        "MaxUsers": -1,
        "MaxStores": -1,
        "MaxProducts": -1,
        "Features": ["BasicReports", "AdvancedReports", "BulkImport", "API", "WhiteLabel"]
      }
    }
  }
}
```

---

## API Endpoints

### Okuma (Admin + SuperAdmin)

```
GET /api/admin/subscriptions/tenant/{tenantId}
    → Subscription + periods + payments
    → Auth: SuperAdmin herkes, Admin kendi tenant'ı

GET /api/admin/subscriptions/status/{tenantId}
    → Status + AccessLevel + DaysUntilExpiry
    → Auth: Aynı

GET /api/admin/subscriptions/alerts
    → Tenant admin için uyarılar
    → Auth: Sadece Admin (SuperAdmin değil)

GET /api/admin/subscriptions/usage
    → Current usage + limits (for feature gating)
    → Auth: Admin (kendi tenant'ı)
```

### Yazma (Sadece SuperAdmin)

```
POST /api/subscriptions
     → Yeni subscription + ilk period oluştur

POST /api/subscriptions/record-payment
     → Ödeme kaydet (Fair Billing v2.0 - handles renewal/reactivation automatically)

POST /api/subscriptions/upgrade
     → Plan VE/VEYA billing cycle değiştir (both supported in single command)
     → Limitler anında güncellenir
     → Monthly ↔ Yearly switching supported

POST /api/subscriptions/cancel
     → İptal et (dönem sonunda - cancel at period end pattern)
```

**Note:** The following endpoints are planned but not yet implemented:

- POST /api/subscriptions/extend-grace → Grace period uzat (FUTURE)
- POST /api/subscriptions/undo-cancellation → Dönem sonu iptali geri al (Undo CancelAtPeriodEnd)

**CRITICAL:** There is NO separate `/change-billing-cycle` endpoint - use `/upgrade` for both plan and billing cycle changes.

---

## Implementation Steps

### Step 1: Domain - Entities ve Enums

**Files:**

- `backend/Domain/Subscriptions/Subscription.cs` (NEW)
- `backend/Domain/Subscriptions/SubscriptionPeriod.cs` (NEW)
- `backend/Domain/Subscriptions/Payment.cs` (NEW)
- `backend/Domain/Subscriptions/BillingCycle.cs` (NEW)
- `backend/Domain/Subscriptions/SubscriptionStatus.cs` (NEW)
- `backend/Domain/Subscriptions/PaymentMethod.cs` (NEW)
- `backend/Domain/Subscriptions/AccessLevel.cs` (NEW)
- `backend/Domain/Subscriptions/SubscriptionErrors.cs` (NEW)
- `backend/Domain/Subscriptions/PaymentErrors.cs` (NEW)

**What:** Domain entity'leri oluştur. `GetStatusSnapshot()` metodu Subscription üzerinde (tek source of truth).

**Testing:** Build başarılı

---

### Step 2: Infrastructure - EF Core Config

**Files:**

- `backend/Infrastructure/Data/Configurations/SubscriptionConfiguration.cs` (NEW)
- `backend/Infrastructure/Data/Configurations/SubscriptionPeriodConfiguration.cs` (NEW)
- `backend/Infrastructure/Data/Configurations/PaymentConfiguration.cs` (NEW)
- `backend/Infrastructure/Data/ApplicationDbContext.cs` (UPDATE)

**What:** DbSet'ler ekle, ilişkileri konfigüre et, decimal precision ayarla.

**Testing:** Build başarılı

---

### Step 3: Database Migration

**Commands:**

```bash
cd backend/Api
dotnet ef migrations add AddSubscriptionEntities --project ../Infrastructure
dotnet ef database update --project ../Infrastructure
```

**Testing:** Tablolar oluştu

---

### Step 4: Existing Data Migration

**What:** SQL ile mevcut Tenant subscription verilerini yeni tablolara taşı.

**Testing:** Tüm tenant'lar subscription'a sahip

---

### Step 5: Application - Configuration & Services ✅ **IMPLEMENTED** (Updated: 2026-01-07 - Cache-Only)

**Files:**

- `backend/Application/Common/Models/SubscriptionOptions.cs` (NEW)
- `backend/Application/Common/Interfaces/ISubscriptionLimitService.cs` ✅ (NEW)
- `backend/Application/Common/Interfaces/ISubscriptionStatusService.cs` ✅ (NEW)
- `backend/Infrastructure/Services/SubscriptionLimitService.cs` ✅ (NEW)
- `backend/Infrastructure/Services/CachedSubscriptionStatusService.cs` ✅ (NEW)
- ~~`backend/Infrastructure/Authentication/JwtClaimTypes.cs`~~ ❌ **REMOVED** (JWT claims approach discarded)
- `backend/Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs` ✅ **NO CHANGES** - Clean, no subscription claims
- `backend/Infrastructure/DependencyInjection.cs` ✅ (UPDATE)

**What:**

- Configuration binding ✅
- Limit service (plan-based limits) ✅
- **Cached status service with IDistributedCache** ✅
- **AddDistributedMemoryCache() for development (Redis-ready interface)** ✅
- **Event-driven cache invalidation via MediatR** ✅
- **Cache-only approach - NO JWT claims!** ✅

**Implementation Details:**

```csharp
// CachedSubscriptionStatusService - Simplified cache-only approach
public class CachedSubscriptionStatusService(
    IApplicationDbContext dbContext,
    IDistributedCache cache,  // Redis-ready interface!
    ILogger<CachedSubscriptionStatusService> logger
) : ISubscriptionStatusService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    public async Task<SubscriptionStatusInfo> GetStatusAsync(int tenantId, CancellationToken ct)
    {
        var cacheKey = $"subscription:status:{tenantId}";

        // Try cache first (~0.05ms in-memory)
        var cachedBytes = await cache.GetAsync(cacheKey, ct);
        if (cachedBytes?.Length > 0)
        {
            return JsonSerializer.Deserialize<SubscriptionStatusInfo>(cachedBytes);
        }

        // Cache miss - fetch from DB
        var info = await FetchFromDatabaseAsync(tenantId, ct);
        await SetCacheAsync(cacheKey, info, ct);
        return info;
    }

    public async Task InvalidateCacheAsync(int tenantId, CancellationToken ct)
    {
        await cache.RemoveAsync($"subscription:status:{tenantId}", ct);
    }
}

// Middleware - Single line cache lookup
public class SubscriptionStatusMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ISubscriptionStatusService statusService,
        ICurrentUser currentUser
    )
    {
        // ... whitelist & auth checks ...

        // Single line! Get from cache (~0.05ms)
        var statusInfo = await statusService.GetStatusAsync(currentUser.TenantId.Value);

        // ... enforce access control ...
    }
}
```

**Cache-First Flow:**

1. Every request → Get status from cache (~0.05ms in-memory)
2. Cache miss → Fetch from DB → Cache for 10 minutes
3. Status changes → Event invalidates cache → Next request gets fresh data

**Why Cache-Only (No JWT Claims)?**

- ✅ **Instant updates** - Payment made? Next request sees new status (no JWT refresh wait)
- ✅ **Clean tokens** - JWT only contains identity claims (UserId, TenantId, Roles)
- ✅ **Simple code** - Single source of truth (cache), no sync issues
- ✅ **Redis-ready** - Change only Program.cs config for multi-instance
- ✅ **Minimal overhead** - 0.05ms cache lookup vs 0.01ms JWT claim parsing = negligible

**Performance Impact:**

- Per request: ~0.04ms slower than JWT claims (100 req/sec = 4ms/sec total)
- Trade-off: Worth it for instant updates + cleaner architecture

**Testing:** ✅ DI configured, build successful, cache verified, middleware simplified

**⚠️ CRITICAL:** `IDistributedCache` kullan - gelecekte Redis'e geçiş için kod değişikliği gerekmez!

---

### Step 6: Application - DTOs

**Files:**

- `backend/Application/Subscriptions/Common/SubscriptionDto.cs`
- `backend/Application/Subscriptions/Common/SubscriptionPeriodDto.cs`
- `backend/Application/Subscriptions/Common/PaymentDto.cs`
- `backend/Application/Subscriptions/Common/SubscriptionDetailDto.cs`
- `backend/Application/Subscriptions/Common/SubscriptionAlertDto.cs`
- `backend/Application/Subscriptions/Common/UsageInfoDto.cs` (NEW)
- `backend/Application/Subscriptions/Common/SubscriptionStatusDto.cs` (NEW)

**What:** DTO'lar, computed alanlarla (Status, AccessLevel, DaysUntilExpiry, Usage)

---

### Step 7: Application - Queries ✅ **IMPLEMENTED**

**Files:**

- `backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs`
- `backend/Application/Subscriptions/GetUsage/GetUsageQuery.cs` ✅

**What:** Query handler'lar ✅

**Note:** `GetCurrentStatusQuery` was removed as redundant - `GetSubscriptionByTenant` already returns complete status information.

---

### Step 8: Application - Commands + Cache Invalidation Events ✅ **IMPLEMENTED**

**Files:**

- `backend/Application/Subscriptions/Events/SubscriptionStatusChangedEvent.cs` ✅ (NEW)
- `backend/Application/Subscriptions/Events/InvalidateSubscriptionCacheHandler.cs` ✅ (NEW)
- `backend/Application/Subscriptions/Create/CreateSubscriptionCommand.cs` ✅
- `backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs` ✅ **FAIR BILLING v2.0**
- `backend/Application/Subscriptions/Renew/RenewSubscriptionCommand.cs` (FUTURE)
- `backend/Application/Subscriptions/Upgrade/UpgradeSubscriptionCommand.cs` ✅ **HANDLES BOTH PLAN AND BILLING CYCLE CHANGES**
- `backend/Application/Subscriptions/ExtendGrace/ExtendGraceCommand.cs`
- `backend/Application/Subscriptions/Cancel/CancelSubscriptionCommand.cs`
- `backend/Application/Subscriptions/UndoCancellation/UndoCancellationCommand.cs`

**What:**

- Command handler'lar
- **MediatR event: `SubscriptionStatusChangedEvent`**
- **Her status değişikliğinde cache invalidate**
- RecordPayment, Upgrade, Cancel, Reactivate → event publish

**CRITICAL:** `UpgradeSubscriptionCommand` is the ONLY way to change plan or billing cycle - no separate ChangeBillingCycle command exists.

**RecordPayment Logic (Fair Billing v2.0 - ~250 lines):**

```csharp
// 1. Find OLDEST unpaid non-trial period
// 2. If no unpaid period found → CREATE NEW period (renewal/reactivation)
// 3. Calculate fair start date based on customer state (existing periods only)
// 4. Apply multiplier: PeriodEnd = Start + (Cycle * PeriodCount)
// 5. Create payment record
// 6. Link payment to period
// 7. Invalidate cache

// Fair Billing Rules:
// - New customer first payment → Start = TODAY
// - Grace period renewal → Start = OldEnd + 1 (continuity)
// - After grace expired → Start = TODAY (new cycle)
// - All periods paid (1 year gap) → Create new period, Start = TODAY

// Multiplier Support:
// - PeriodCount = 1: 1 month/year
// - PeriodCount = 3: 3 months/years
// - PeriodCount = 12: yearly (with discount for monthly plan)

// Trial periods (IsTrial=true, Amount=0) are SKIPPED
// CRITICAL: No manual RenewSubscription needed - RecordPayment handles everything
```

---

### Step 9: Application - Limit Checks Integration

**Files:**

- `backend/Application/Stores/Create/CreateStoreCommand.cs` (UPDATE)
- `backend/Application/Products/Create/CreateProductCommand.cs` (UPDATE)
- `backend/Application/Users/Create/CreateUserCommand.cs` (UPDATE)

**What:** `ISubscriptionLimitService` inject et, limit kontrolü ekle

**Testing:** Limit aşılınca 403 dönüyor

---

### Step 10: API - Middleware (JWT-First, Optimized) ✅ **IMPLEMENTED**

**Files:**

- `backend/Api/Middleware/SubscriptionStatusMiddleware.cs` ✅ (NEW)
- `backend/Api/Extensions/SubscriptionMiddlewareExtensions.cs` (NEW)
- `backend/Api/Program.cs` (UPDATE)

**What:**

- **JWT-first approach:** Token'daki claim'lerden status oku (0 DB hit)
- **Fallback:** Claim expired ise cached service'e git
- Response header'lar: `X-Subscription-Status`, `X-Access-Level` ✅
- 402 (Payment Required) for Inactive ✅
- 403 (Forbidden) for Suspended + write operation ✅

**Testing:**

- Token valid iken DB query yok (log'da cache hit)
- Suspended user write yapamıyor
- Inactive user sadece payment'a erişebiliyor

---

### Step 11: API - Endpoints

**Files:**

- `backend/Api/Endpoints/Admin/Subscriptions.cs` (NEW)
- `backend/Api/Endpoints/Platform/SubscriptionManagement.cs` (NEW)

**What:** Minimal API endpoints

---

### Step 12: Dashboard Update

**Files:**

- `backend/Application/Admin/Dashboard/GetDashboardStatistics/GetDashboardStatisticsQuery.cs` (UPDATE)

**What:** Subscription health stats ekle (active, overdue, suspended, inactive count)

---

### Step 13: Frontend - NSwag

**Commands:**

```bash
cd backend/Api && dotnet run  # Terminal 1
cd angular && npm run nswag   # Terminal 2
```

---

### Step 14: Frontend - Subscription Store ✅ **IMPLEMENTED**

**Files:**

- `angular/src/app/core/state/subscription.store.ts` ✅ (NEW)

**What:** Subscription status, access level, computed signals ✅

**Implementation Details:**

- Signal-based state: `status`, `accessLevel`, `daysUntilExpiry` ✅
- Computed signals: `isReadOnly`, `isPaymentOnly`, `canEdit`, `canAdd` ✅
- Banner logic: `showPaymentBanner`, `bannerSeverity`, `bannerMessage` ✅
- State management: `updateSubscriptionState()`, `reset()` ✅

---

### Step 15: Frontend - HTTP Interceptor ✅ **IMPLEMENTED**

**Files:**

- `angular/src/app/core/interceptors/subscription-status.interceptor.ts` ✅ (NEW)
- `angular/src/app/app.config.ts` ✅ (UPDATE - interceptor registered)

**What:** 402/403 handling, header parsing, redirect logic ✅

**Implementation Details:**

- Header parsing: `X-Subscription-Status`, `X-Access-Level`, `X-Days-Until-Expiry` ✅
- Store update: `subscriptionStore.updateSubscriptionState()` on every response ✅
- 402 Payment Required: Error message + redirect to `/subscription/payment` ✅
- 403 Forbidden: Subscription-specific error handling ✅
- MessageHelper integration for user notifications ✅

---

### Step 16: Frontend - Banner Component ✅ **IMPLEMENTED** (2026-01-07)

**Files:**

- `angular/src/app/core/components/subscription-banner/subscription-banner.ts` ✅
- `angular/src/app/core/components/subscription-banner/subscription-banner.html` ✅
- `angular/src/app/core/layout/app-shell.ts` ✅ (UPDATE - import added)
- `angular/src/app/core/layout/app-shell.html` ✅ (UPDATE - banner integrated)

**What:** Global uyarı banner'ı - Overdue/Suspended durumda kullanıcıyı bilgilendirir

**Implementation:**

- ✅ Banner component mevcut ve çalışıyor
- ✅ `SubscriptionStore` ile entegre (`showPaymentBanner`, `bannerMessage`, `bannerSeverity`)
- ✅ App shell'e eklendi (main content area'nın hemen başında)
- ✅ "Ödeme Yap" butonu → `/subscription/payment` route'una yönlendirir
- ✅ PrimeNG Message component kullanılıyor (severity: warn/error)

**Features:**

- Conditional display: Sadece Overdue/Suspended durumda gösterilir
- Severity logic: Overdue = warn (yellow), Suspended = error (red)
- User-friendly messages: Türkçe uyarı metinleri
- Payment redirect: Kullanıcıyı ödeme sayfasına yönlendirir

**Build Status:** ✅ Build successful (9.436 seconds)

---

### Step 17: Frontend - Read-Only Directive

**Files:**

- `angular/src/app/shared/directives/subscription-required.directive.ts` (NEW)

**What:** Suspended modda UI elementlerini disable et

---

### Step 18: Frontend - Payment Page ✅ **IMPLEMENTED** (2026-01-07)

**Files:**

- `angular/src/app/features/subscription/payment/payment.ts` ✅
- `angular/src/app/features/subscription/payment/payment.html` ✅
- `angular/src/app/features/subscription/subscription.routes.ts` ✅
- `angular/src/app/app.routes.ts` ✅ (route already registered)

**What:** Ödeme bilgileri sayfası - Manuel ödeme talimatları (bank details, instructions)

**Implementation:**

- ✅ Component created with bank details display
- ✅ IBAN, account holder, branch information
- ✅ Copy-to-clipboard functionality for IBAN and payment description
- ✅ Tenant ID included in payment description
- ✅ Step-by-step payment instructions (Turkish)
- ✅ Support contact info (destek@kuyumsmart.com)
- ✅ Current subscription details display (if exists)
- ✅ Status-based alerts (Active/Overdue/Suspended/Inactive)

**Features:**

- Always accessible: Even for Inactive subscriptions (whitelisted in middleware)
- rxResource: Reactive subscription data fetching
- PrimeNG components: Card, Message, Divider for professional UI
- User guidance: Clear instructions for manual bank transfer
- No online payment: Manual verification by SuperAdmin (24h processing)

**Route:** `/subscription/payment`

**Build Status:** ✅ Build successful

---

### Step 19: Frontend - Usage Display ⚠️ **PARTIALLY IMPLEMENTED**

**Files:**

- `angular/src/app/features/admin/stores/stores.ts` (UPDATE)
- `angular/src/app/features/admin/products/products.ts` (UPDATE)
- `angular/src/app/features/admin/users/users.ts` (UPDATE)

**What:** Limit progress bar'ları, "X / Y kullanıldı" gösterimi

**Status:**

- Backend: `GetUsageQuery` ✅ implemented
- NSwag Client: Method may be missing (TODO comment found)
- Frontend UI: ❌ No usage widgets implemented yet

**TODO:**

1. Verify/regenerate NSwag client for `getUsage()` endpoint
2. Create usage widget component (progress bar + count display)
3. Integrate into Stores, Products, Users pages

---

### Step 19.5: Frontend - CreateSubscription in Management Dialog ✅ **IMPLEMENTED** (2026-01-07)

**Files:**

- `angular/src/app/features/platform/subscriptions/subscription-management-dialog/subscription-management-dialog.ts` ✅ (UPDATE)
- `angular/src/app/features/platform/subscriptions/subscription-management-dialog/subscription-management-dialog.html` ✅ (UPDATE)
- `angular/src/app/features/platform/subscriptions/subscriptions.ts` ✅ (SIMPLIFIED)
- `angular/src/app/features/platform/subscriptions/subscriptions.html` ✅ (SIMPLIFIED)

**What:** CreateSubscription Form integrated into SubscriptionManagementDialog - Single dialog handles both empty state (create) and existing subscription (manage)

**Implementation Details:**

- ✅ **Simplified Architecture:**
  - Removed unnecessary `create-subscription-dialog` component
  - Single `SubscriptionManagementDialog` now handles both scenarios
  - Empty state shows create form instead of just a button
- ✅ **Form Fields (Empty State):**
  - `plan` (Select): Basic / Pro / Enterprise with descriptions
  - `billingCycle` (RadioButton): Monthly / Yearly
  - `isTrial` (Checkbox): Trial mode with 30-day explanation
- ✅ **Features:**
  - Smart state detection: `!subscription()` = create form, `subscription()` = management tabs
  - Form validation (required fields)
  - Submitting state (loading indicator)
  - Success/error handling with MessageHelper
  - Auto-refresh parent list on success
  - Info panel explaining subscription creation rules
- ✅ **Workflow:**
  1. User clicks "Subscription Yönet" for any tenant
  2. Dialog opens and fetches subscription data
  3. If no subscription exists → Create form displayed
  4. If subscription exists → Management tabs displayed
  5. Single consistent UX pattern

**Build Status:** ✅ Build successful (8.5 seconds, 1.35 MB bundle)

**Benefits:**

- ✅ Less code duplication
- ✅ Consistent UX (one dialog for all subscription operations)
- ✅ Simpler component tree
- ✅ Easier to maintain

---

### Step 20: Frontend - Tenant Subscription Page

**Files:**

- `angular/src/app/features/admin/tenant-subscription/tenant-subscription.ts`
- `angular/src/app/features/admin/tenant-subscription/tenant-subscription.html`

**What:** Yeni API'yi kullan, period/payment history, usage göster

---

### Step 21: Frontend - SuperAdmin Dashboard

**Files:**

- `angular/src/app/features/super-admin/dashboard/dashboard.ts`
- `angular/src/app/features/super-admin/dashboard/dashboard.html`

**What:** Subscription health widget'ları ekle

---

### Step 22: Deprecate Old Fields

**Files:**

- `backend/Domain/Tenants/Tenant.cs` ([Obsolete] ekle)
- `backend/Domain/Tenants/PaymentHistory.cs` ([Obsolete] ekle)

**What:** Eski alanları deprecated işaretle (silme, rollback için kalsın)

---

## Kararlar

| Karar               | Seçim                                    | Sebep                                                      |
| ------------------- | ---------------------------------------- | ---------------------------------------------------------- |
| **Trial**           | 30 gün, tüm planlar aynı                 | Basit, config'den değiştirilebilir                         |
| **Grace**           | 7 gün                                    | Standart                                                   |
| **Suspension**      | 30 gün (read-only)                       | Kullanıcı verisine erişebilsin                             |
| **Inactive**        | Payment-only                             | Full block değil, her zaman ödeme yapabilsin               |
| **Feature Gating**  | Config-based limits + Explicit injection | Test edilebilir, override edilebilir                       |
| **Limit Downgrade** | Grandfather Clause                       | Veri kaybı yok, yeni ekleme bloklu                         |
| **Status Caching**  | JWT Claims + IDistributedCache (5 dk)    | Her istekte DB yok, event-driven invalidation, Redis-ready |
| **Limit Storage**   | appsettings.json                         | Basit, genellikle yeterli                                  |
| **Custom Limits**   | YOK (v1'de)                              | İleride enterprise için eklenebilir                        |
| **Fiyatlandırma**   | appsettings.json                         | Basit, yeterli                                             |
| **External ID'ler** | YOK                                      | Şu an gerek yok                                            |
| **IdempotencyKey**  | YOK                                      | Manuel giriş, SuperAdmin dikkatli                          |
| **PaymentStatus**   | YOK                                      | Hep completed (manuel giriş)                               |
| **Currency**        | YOK (TRY varsayılır)                     | Tek para birimi                                            |

---

## Başarı Kriterleri

✅ Status computed, hiç saklanmıyor  
✅ Grace period çalışıyor (7 gün)  
✅ Suspension period çalışıyor (30 gün, read-only)  
✅ Inactive = payment-only (full block değil)  
✅ Feature gating çalışıyor (plan-based limits)  
✅ **Caching çalışıyor (JWT + IDistributedCache, 5 dk TTL, Redis-ready)**  
✅ **Downgrade grandfather clause çalışıyor**  
✅ SuperAdmin her şeyi yapabiliyor  
✅ Trial çalışıyor (30 gün)  
✅ Audit trail tam  
✅ **Frontend banner'ları çalışıyor (app shell'e entegre)** 🎉  
✅ **Payment page çalışıyor (manual payment instructions)** 🎉  
⚠️ Frontend read-only modu directive eksik (opsiyonel)  
⚠️ Dashboard subscription health gösteriyor (query missing)  
⚠️ Usage/limits frontend'de görünüyor (UI missing)  
✅ Mevcut veriler migrate edildi  
✅ **Kod derleniyor (Build: 9.436s, 1.37 MB bundle)**

---

## 📊 Implementation Status Summary (Updated: 2026-01-08)

| Feature                                      | Backend               | NSwag Client      | Frontend UI                           | Status      |
| -------------------------------------------- | --------------------- | ----------------- | ------------------------------------- | ----------- |
| **Subscription CRUD**                        | ✅                    | ✅                | ✅ Create form implemented            | 100%        |
| **Status Caching (JWT + IDistributedCache)** | ✅                    | N/A               | ✅ Store ready                        | 100%        |
| **Subscription Alerts**                      | ✅ Middleware Headers | N/A (Store-based) | ✅ **NOTIFICATIONS COMPONENT**        | **100%** ✅ |
| **Usage Limits**                             | ✅ Query + Service    | ⚠️ May be missing | ❌ No widgets                         | 33%         |
| **HTTP Interceptor (402/403)**               | ✅ Middleware         | N/A               | ✅ Full impl + Backend error messages | 100%        |
| **Subscription Store**                       | N/A                   | N/A               | ✅ Signals + computed                 | 100%        |
| **Payment Banner**                           | N/A                   | N/A               | ✅ **FULLY IMPLEMENTED**              | **100%** ✅ |
| **Payment Page**                             | N/A                   | N/A               | ✅ **FULLY IMPLEMENTED**              | **100%** ✅ |
| **Read-Only Directive**                      | N/A                   | N/A               | ❌ Not implemented                    | 0%          |
| **Limit Service**                            | ✅ Full impl          | N/A               | N/A                                   | 100%        |
| **Middleware (Status Check)**                | ✅ Full impl          | N/A               | N/A                                   | 100%        |
| **Tenant Subscription Status Display**       | ✅                    | ✅                | ✅ **FULLY IMPLEMENTED**              | **100%** ✅ |

**Overall Backend Progress:** 95% ✅  
**Overall Frontend Progress:** 92% ✅ (Subscription Notifications + Tenant Status + Backend Error Messages!)

### ✅ Newly Completed (2026-01-08)

1. ✅ **Subscription Notifications Component** - Refactored to use SubscriptionStore (no backend calls)
   - Only visible for TenantAdmin users
   - Reads from SubscriptionStore (already populated by middleware headers)
   - Zero network overhead (uses existing state)
   - Shows bell icon with badge only when there's a problem

2. ✅ **Tenant Subscription Status Display** - Enhanced tenants table
   - Displays subscription status (Active, Overdue, Suspended, Inactive)
   - Shows subscription plan (Basic, Pro, Enterprise)
   - Displays days until expiry information
   - Proper color coding with severity levels

3. ✅ **Backend Error Messages Integration** - Single source of truth
   - Interceptor extracts error messages from 402/403 responses
   - SubscriptionStore now stores backend error messages
   - `bannerMessage` computed signal prefers backend messages over fallbacks
   - Eliminates duplicate error message definitions
   - Consistent messaging across backend and frontend

### Architecture Improvements

**Before (❌):**

- Notifications component made backend API calls for each user
- Duplicate error messages in backend middleware and frontend store
- TenantDto didn't properly expose subscription status
- Notifications shown to both SuperAdmin and TenantAdmin

**After (✅):**

- Notifications component uses existing SubscriptionStore (zero API calls)
- Single source of truth: Backend error messages used in frontend
- TenantDto properly exposes SubscriptionStatusDto with all fields
- Notifications only for TenantAdmin (SuperAdmin doesn't need them)
- Proper separation of concerns (middleware → interceptor → store → component)

### Remaining Frontend Tasks

1. ❌ **Usage Limits Widgets** - Progress bars in Stores/Products/Users pages
2. ❌ **Read-Only Directive** - `appSubscriptionRequired` for form controls

---

## Rollback

1. Eski Tenant subscription alanları duruyor
2. Eski PaymentHistory tablosu duruyor
3. Down migration yeni tabloları siler
4. Middleware kaldırılır → eski davranış
5. Kod revert = eski sistem

---

## Gemini Review'den Alınan Aksiyonlar

| Öneri                     | Aksiyon                                                                          |
| ------------------------- | -------------------------------------------------------------------------------- |
| Period Çakışması Kontrolü | ✅ CreateSubscriptionPeriod validator'a eklendi                                  |
| Feature Gating            | ✅ Bu planda detaylı eklendi                                                     |
| Fatura Numarası           | ❌ Manual, harici kesilecek (InvoiceUrl yeterli)                                 |
| Kısmi Ödeme               | ❌ "Kısmi ödeme yoktur" kuralı, ya tam ya hiç                                    |
| CurrentPlan vs Snapshot   | ✅ Subscription.Plan = genel niyet, Period.Snapshot = aktif haklar               |
| **Performans (Caching)**  | ✅ JWT Claims + IDistributedCache hybrid, event-driven invalidation, Redis-ready |
| **Limit Downgrade**       | ✅ Grandfather Clause pattern: mevcut veri korunur, yeni ekleme bloklu           |

---

## Code Review & Fix Plan

A comprehensive code review identified 17 issues (2 bugs, 3 design issues, 5 code quality items, 7 observations) across the subscription system.

- **Full review:** [`docs/SUBSCRIPTION-CODE-REVIEW.md`](SUBSCRIPTION-CODE-REVIEW.md)
- **Step-by-step implementation plan:** [`docs/SUBSCRIPTION-FIX-PLAN.md`](SUBSCRIPTION-FIX-PLAN.md)
- **Score:** 7.9/10 (consolidated from 5 independent reviewers)

Key fixes include:

- Midnight-boundary cache TTL with `TimeProvider` (DESIGN-2)
- Double `Add()` in `RecordPaymentCommand` (BUG-1)
- Currency hardcoded as USD instead of TRY in frontend (CODEX-6)
- `user.id` used instead of `user.tenantId` in payment form (CODEX-5)
- Store defaults changed from `Active`/`Full` to `Inactive`/`PaymentOnly` (CQ-4)

---
