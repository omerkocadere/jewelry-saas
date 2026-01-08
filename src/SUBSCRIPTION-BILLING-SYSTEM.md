# Modern SaaS Subscription & Billing System (v5)

**Branch:** `feature/subscription-billing-system`  
**Description:** Complete subscription system with feature gating, grace periods, and suspended user handling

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

## Entity Model

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                              TENANT (existing)                               │
│  (no changes needed)                                                        │
└─────────────────────────────────────────────────────────────────────────────┘
                                    │
                                    │ 1:N
                                    ▼
┌─────────────────────────────────────────────────────────────────────────────┐
│                           SUBSCRIPTION                                       │
├─────────────────────────────────────────────────────────────────────────────┤
│  Id                        int (PK)                                         │
│  TenantId                  int (FK)                                         │
│  Plan                      SubscriptionPlan (Basic/Pro/Enterprise)          │
│  BillingCycle              BillingCycle (Monthly/Yearly)                    │
│  StartedAt                 DateOnly                                         │
│  EndedAt                   DateOnly? (null = active)                        │
│  CancelAtPeriodEnd         bool (scheduled cancellation)                    │
│  CancellationReason        string?                                          │
│  --- Audit Fields (inherited) ---                                           │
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
│  PlanSnapshot              SubscriptionPlan (plan at period creation)       │
│  IsTrial                   bool                                             │
│  PaymentId                 int? (FK, null = unpaid)                         │
│  --- Audit Fields (inherited) ---                                           │
└─────────────────────────────────────────────────────────────────────────────┘
                                    │
                                    │ N:1
                                    ▼
┌─────────────────────────────────────────────────────────────────────────────┐
│                              PAYMENT                                         │
├─────────────────────────────────────────────────────────────────────────────┤
│  Id                        int (PK)                                         │
│  TenantId                  int (FK)                                         │
│  Amount                    decimal (18,2)                                   │
│  PaidAt                    DateTimeOffset                                   │
│  PaymentMethod             PaymentMethod (Manual/BankTransfer/CreditCard)   │
│  TransactionReference      string? (bank dekont no, vb.)                    │
│  InvoiceUrl                string?                                          │
│  Notes                     string?                                          │
│  --- Audit Fields (inherited) ---                                           │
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
    Overdue,    // PeriodEnd < now <= GracePeriodEnd
    Suspended,  // now > GracePeriodEnd (7 days) AND now <= GracePeriodEnd + 30 days
    Inactive    // now > GracePeriodEnd + 30 days OR EndedAt != null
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

## 🆕 Performans: Subscription Status Caching

### Problem

Gemini haklı! Her HTTP isteğinde `GetCurrentStatusAsync()` çağırmak = her istekte DB query. 

**Örnek:** 100 concurrent user × 10 request/sec = **1,000 DB query/sec** sadece subscription kontrolü için!

### Çözüm: JWT Claims + IMemoryCache Hybrid

**Neden bu yaklaşım?**
- JWT Claims: Login'de subscription status token'a gömülür, her istekte DB'ye gerek yok
- IMemoryCache: Fallback + status değişikliklerinde güncel bilgi
- Event-driven invalidation: Ödeme yapılınca cache temizlenir

### Implementation

#### 1. JWT Claims'e Subscription Bilgisi Ekle

```csharp
// Infrastructure/Authentication/JwtClaimTypes.cs
public static class JwtClaimTypes
{
    public const string SubscriptionStatus = "sub_status";    // Active/Overdue/Suspended/Inactive
    public const string AccessLevel = "access_level";          // Full/ReadOnly/PaymentOnly
    public const string SubscriptionPlan = "sub_plan";        // Basic/Pro/Enterprise
    public const string StatusExpiresAt = "sub_status_exp";   // Cache validity timestamp
}

// Token generation'da
public async Task<string> GenerateAccessToken(ApplicationUser user)
{
    var subscription = await GetSubscriptionAsync(user.TenantId);
    var status = subscription?.GetCurrentStatus() ?? SubscriptionStatus.Inactive;
    
    var claims = new[]
    {
        // ... existing claims ...
        new Claim(JwtClaimTypes.SubscriptionStatus, status.ToString()),
        new Claim(JwtClaimTypes.AccessLevel, subscription?.GetAccessLevel().ToString() ?? "PaymentOnly"),
        new Claim(JwtClaimTypes.SubscriptionPlan, subscription?.Plan.ToString() ?? "Basic"),
        // Status 5 dakika geçerli, sonra refresh gerekir
        new Claim(JwtClaimTypes.StatusExpiresAt, DateTime.UtcNow.AddMinutes(5).Ticks.ToString())
    };
    // ...
}
```

#### 2. Claims Extension Methods

```csharp
// Infrastructure/Authentication/ClaimsPrincipalExtensions.cs
public static SubscriptionStatus GetSubscriptionStatus(this ClaimsPrincipal principal)
{
    var claim = principal.FindFirst(JwtClaimTypes.SubscriptionStatus)?.Value;
    return Enum.TryParse<SubscriptionStatus>(claim, out var status) 
        ? status 
        : SubscriptionStatus.Inactive;
}

public static AccessLevel GetAccessLevel(this ClaimsPrincipal principal)
{
    var claim = principal.FindFirst(JwtClaimTypes.AccessLevel)?.Value;
    return Enum.TryParse<AccessLevel>(claim, out var level) 
        ? level 
        : AccessLevel.PaymentOnly;
}

public static bool IsSubscriptionStatusExpired(this ClaimsPrincipal principal)
{
    var claim = principal.FindFirst(JwtClaimTypes.StatusExpiresAt)?.Value;
    if (!long.TryParse(claim, out var ticks)) return true;
    return DateTime.UtcNow.Ticks > ticks;
}
```

#### 3. Cached Status Service (IDistributedCache)

**⚠️ CRITICAL:** `IDistributedCache` kullan, `IMemoryCache` değil!

**Neden?**
- Sticky Session ile uyumlu (şu an in-memory)
- Redis'e geçiş için kod değişikliği YOK
- Sadece `Program.cs` konfigürasyonu değişir

```csharp
// Infrastructure/Services/CachedSubscriptionStatusService.cs
public class CachedSubscriptionStatusService(
    IApplicationDbContext dbContext,
    IDistributedCache cache,  // 👈 IMemoryCache değil!
    ILogger<CachedSubscriptionStatusService> logger
) : ISubscriptionStatusService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    
    public async Task<SubscriptionStatusInfo> GetStatusAsync(int tenantId, CancellationToken ct = default)
    {
        var cacheKey = $"sub_status_{tenantId}";
        
        // IDistributedCache byte[] ile çalışır
        var cachedBytes = await cache.GetAsync(cacheKey, ct);
        if (cachedBytes is not null)
        {
            var cached = JsonSerializer.Deserialize<SubscriptionStatusInfo>(cachedBytes);
            logger.LogDebug("Cache hit for tenant {TenantId}", tenantId);
            return cached!;
        }
        
        logger.LogDebug("Cache miss for tenant {TenantId}, fetching from DB", tenantId);
        
        var subscription = await dbContext.Subscriptions
            .Include(s => s.Periods.OrderByDescending(p => p.PeriodEnd).Take(1))
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.EndedAt == null, ct);
        
        var status = subscription?.GetCurrentStatus() ?? SubscriptionStatus.Inactive;
        var accessLevel = subscription?.GetAccessLevel() ?? AccessLevel.PaymentOnly;
        
        var result = new SubscriptionStatusInfo(status, accessLevel, subscription?.Plan);
        
        // Serialize to JSON bytes
        var bytes = JsonSerializer.SerializeToUtf8Bytes(result);
        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheDuration
        };
        await cache.SetAsync(cacheKey, bytes, options, ct);
        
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

// Program.cs'de registration
// Development & Single Instance (şu an):
builder.Services.AddDistributedMemoryCache();

// Future: Multi-instance + Redis (kod değişikliği YOK!):
// builder.Services.AddStackExchangeRedisCache(options => {
//     options.Configuration = configuration["Redis:ConnectionString"];
// });
```

### IMemoryCache vs IDistributedCache Karşılaştırması

| Özellik | `IMemoryCache` | **`IDistributedCache`** (Planımız) | `Redis` |
|---------|----------------|-------------------------------------|---------|
| **Interface** | `IMemoryCache` | `IDistributedCache` | `IDistributedCache` |
| **Depolama** | RAM (in-process) | RAM (in-process) | External (Redis) |
| **Sticky Session** | Uyumlu | ✅ Uyumlu | ✅ Tüm instance'lar share eder |
| **Redis Geçişi** | ❌ Kod değişikliği gerekir | ✅ Sadece config değişir | Zaten Redis |
| **Serialization** | Object (native) | Byte[] (JSON) | Byte[] (JSON) |
| **Async Support** | ❌ Yok | ✅ Var | ✅ Var |
| **Maliyet** | Bedava | Bedava | $$$ |
| **Kod Örneği** | `cache.Set(key, obj)` | `await cache.SetAsync(key, bytes)` | `await cache.SetAsync(key, bytes)` |

**Karar:** `IDistributedCache` kullan - gelecek için hazır ol!

#### 4. Event-Driven Cache Invalidation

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
public async Task<Result> Handle(RecordPaymentCommand request, CancellationToken ct)
{
    // ... payment logic ...
    
    // Publish event to invalidate cache (async)
    await mediator.Publish(new SubscriptionStatusChangedEvent(subscription.TenantId), ct);
    
    return Result.Success();
}
```

#### 5. Optimized Middleware (JWT-First)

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

### Performans Karşılaştırması

| Senaryo | DB Query/sec (100 user, 10 req/sec) |
|---------|-------------------------------------|
| **Cache yok** | 1,000 query/sec |
| **5 dk cache** | ~20 query/min (cache miss'ler) |
| **JWT + Cache** | ~0 query/sec (token valid iken) |

### Cache Invalidation Triggers

- ✅ Payment recorded
- ✅ Subscription upgraded/downgraded
- ✅ Grace extended
- ✅ Subscription cancelled
- ✅ Subscription reactivated
- ✅ Token refresh (JWT claims güncellenir)

---

## Status Computation

```csharp
// On Subscription entity
public SubscriptionStatus GetCurrentStatus()
{
    // Subscription kapandıysa inactive
    if (EndedAt.HasValue)
        return SubscriptionStatus.Inactive;
    
    // Son period'u bul
    var latestPeriod = Periods
        .OrderByDescending(p => p.PeriodEnd)
        .FirstOrDefault();
    
    if (latestPeriod is null)
        return SubscriptionStatus.Inactive;
    
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    
    // Active: Dönem içinde
    if (today <= latestPeriod.PeriodEnd)
        return SubscriptionStatus.Active;
    
    // Overdue: Grace period içinde (7 gün)
    if (today <= latestPeriod.GracePeriodEnd)
        return SubscriptionStatus.Overdue;
    
    // Suspended: Grace bitti, +30 gün içinde (read-only)
    var suspensionEnd = latestPeriod.GracePeriodEnd.AddDays(30);
    if (today <= suspensionEnd)
        return SubscriptionStatus.Suspended;
    
    // Inactive: 30 gün de geçti
    return SubscriptionStatus.Inactive;
}

// Access level from status
public AccessLevel GetAccessLevel()
{
    return GetCurrentStatus() switch
    {
        SubscriptionStatus.Active => AccessLevel.Full,
        SubscriptionStatus.Overdue => AccessLevel.Full, // Still full access in grace
        SubscriptionStatus.Suspended => AccessLevel.ReadOnly,
        SubscriptionStatus.Inactive => AccessLevel.PaymentOnly,
        _ => AccessLevel.PaymentOnly
    };
}
```

---

## 🆕 Feature Gating (Plan-Based Limits)

### Plan Limits Configuration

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

| Status | Login | View Data | Edit Data | Add New | Payment Page |
|--------|-------|-----------|-----------|---------|--------------|
| **Active** | ✅ | ✅ | ✅ | ✅ | ✅ |
| **Overdue** | ✅ | ✅ | ✅ | ✅ | ✅ (banner göster) |
| **Suspended** | ✅ | ✅ (read-only) | ❌ | ❌ | ✅ |
| **Inactive** | ✅ | ❌ | ❌ | ❌ | ✅ (sadece bu) |

### Timeline

```
                    Grace (7 gün)           Suspension (30 gün)
    PeriodEnd ──────────────────────────────────────────────────────→ Full Block
        │                    │                        │                    │
   Active               Overdue                  Suspended            Inactive
   (full)              (full+banner)            (read-only)        (payment only)
```

### Backend Implementation

#### 1. Subscription Status Middleware

```csharp
// Api/Middleware/SubscriptionStatusMiddleware.cs
public class SubscriptionStatusMiddleware(RequestDelegate next)
{
    // Whitelist: Her zaman erişilebilir endpoint'ler
    private static readonly string[] AllowedPaths =
    [
        "/api/auth",              // Login/logout
        "/api/users/profile",     // Profile (GET only)
        "/api/subscriptions",     // Payment sayfası için
        "/api/platform"           // SuperAdmin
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
        var status = await statusService.GetCurrentStatusAsync(context.User.GetTenantId());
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

```typescript
// core/interceptors/subscription-status.interceptor.ts
export const subscriptionStatusInterceptor: HttpInterceptorFn = (req, next) => {
  const router = inject(Router);
  const messageHelper = inject(MessageHelper);
  const subscriptionStore = inject(SubscriptionStore);
  
  return next(req).pipe(
    tap((event) => {
      if (event instanceof HttpResponse) {
        // Update status from headers
        const status = event.headers.get('X-Subscription-Status');
        const accessLevel = event.headers.get('X-Access-Level');
        
        if (status) {
          subscriptionStore.setStatus(status as SubscriptionStatus);
        }
        if (accessLevel) {
          subscriptionStore.setAccessLevel(accessLevel as AccessLevel);
        }
      }
    }),
    catchError((error: HttpErrorResponse) => {
      if (error.status === 402) {
        // Payment Required - Inactive
        messageHelper.showError('Aboneliğiniz sona erdi', 'Devam etmek için ödeme yapın.');
        router.navigate(['/subscription/payment']);
        return EMPTY;
      }
      
      if (error.status === 403 && error.error?.error?.startsWith('Subscription.')) {
        // Suspended - write operation blocked
        messageHelper.showWarn('İşlem Engellendi', error.error.message);
        return EMPTY;
      }
      
      return throwError(() => error);
    })
  );
};
```

#### 3. Subscription Store (Frontend State)

```typescript
// core/state/subscription.store.ts
@Injectable({ providedIn: 'root' })
export class SubscriptionStore {
  readonly #status = signal<SubscriptionStatus>(SubscriptionStatus.Active);
  readonly #accessLevel = signal<AccessLevel>(AccessLevel.Full);
  readonly #daysUntilExpiry = signal<number | null>(null);
  
  readonly status = this.#status.asReadonly();
  readonly accessLevel = this.#accessLevel.asReadonly();
  readonly daysUntilExpiry = this.#daysUntilExpiry.asReadonly();
  
  readonly isReadOnly = computed(() => 
    this.#accessLevel() === AccessLevel.ReadOnly
  );
  
  readonly showPaymentBanner = computed(() => 
    this.#status() === SubscriptionStatus.Overdue ||
    this.#status() === SubscriptionStatus.Suspended
  );
  
  readonly bannerSeverity = computed(() => {
    switch (this.#status()) {
      case SubscriptionStatus.Overdue: return 'warn';
      case SubscriptionStatus.Suspended: return 'error';
      default: return 'info';
    }
  });
  
  readonly bannerMessage = computed(() => {
    const days = this.#daysUntilExpiry();
    switch (this.#status()) {
      case SubscriptionStatus.Overdue:
        return `Ödeme süreniz geçti! ${days} gün içinde askıya alınacak.`;
      case SubscriptionStatus.Suspended:
        return 'Hesabınız askıda. Sadece verileri görüntüleyebilirsiniz.';
      default:
        return '';
    }
  });
  
  setStatus(status: SubscriptionStatus): void {
    this.#status.set(status);
  }
  
  setAccessLevel(level: AccessLevel): void {
    this.#accessLevel.set(level);
  }
}
```

#### 4. Global Banner Component

```typescript
// core/components/subscription-banner/subscription-banner.ts
@Component({
  selector: 'app-subscription-banner',
  standalone: true,
  imports: [CommonModule, MessageModule, ButtonModule],
  template: `
    @if (store.showPaymentBanner()) {
      <p-message 
        [severity]="store.bannerSeverity()"
        [text]="store.bannerMessage()"
        styleClass="w-full mb-0">
        <ng-template pTemplate="content">
          <div class="flex items-center justify-between w-full">
            <span>{{ store.bannerMessage() }}</span>
            <p-button 
              label="Ödeme Yap" 
              severity="contrast"
              size="small"
              (onClick)="goToPayment()">
            </p-button>
          </div>
        </ng-template>
      </p-message>
    }
  `
})
export class SubscriptionBanner {
  store = inject(SubscriptionStore);
  private router = inject(Router);
  
  goToPayment(): void {
    this.router.navigate(['/subscription/payment']);
  }
}
```

#### 5. UI Disabled State (Read-Only Mode)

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
  selector: 'app-subscription-payment',
  standalone: true,
  imports: [/* ... */],
  templateUrl: './payment.html'
})
export class SubscriptionPayment {
  subscription = signal<SubscriptionDetailDto | null>(null);
  
  // Bank details for manual payment
  bankDetails = {
    bankName: 'Ziraat Bankası',
    iban: 'TR00 0000 0000 0000 0000 0000 00',
    accountHolder: 'KuyumSmart A.Ş.',
    description: 'Tenant ID: {tenantId} - Abonelik Ödemesi'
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

### 1. Normal Ödeme
```
Period 1: 1 Ocak - 31 Ocak, Grace: 1-7 Şubat
28 Ocak: Ödeme alındı → Period 2: 1 Şubat - 28 Şubat
```

### 2. Grace İçi Ödeme
```
Period 1: 1 Ocak - 31 Ocak, Grace: 1-7 Şubat
5 Şubat: Ödeme alındı (grace içinde)
→ Period 2: 1 Şubat - 28 Şubat (takvimden, ödeme tarihinden değil)
→ Aynı subscription devam
```

### 3. Suspended İçi Ödeme (Reaktivasyon)
```
Period 1: 1 Ocak - 31 Ocak, Grace: 1-7 Şubat
Suspended: 8 Şubat - 9 Mart

20 Şubat: Ödeme (suspended içinde) →
→ Aynı subscription aktif edilir
→ Period 2: 20 Şubat - 19 Mart (ödeme tarihinden)
⚠️ 8-20 Şubat arası read-only erişim vardı
```

### 4. Inactive Sonrası Ödeme (Yeni Subscription)
```
Subscription #1:
  Period 1: 1 Ocak - 31 Ocak, Grace: 1-7 Şubat
  Suspended: 8 Şubat - 9 Mart
  EndedAt: 9 Mart (otomatik)

15 Mart: Ödeme →
Subscription #2 (YENİ kayıt):
  Period 1: 15 Mart - 14 Nisan
  
⚠️ 9-15 Mart arası payment-only erişim
```

### 5. Anlık Plan Değişikliği
```
SuperAdmin Pro'ya yükseltiyor:
- Mevcut period'un PlanSnapshot'ını değiştir
- Yeni limitler hemen aktif
```

### 6. Planlı İptal
```
CancelAtPeriodEnd = true
→ Dönem sonuna kadar full erişim
→ Grace + Suspension sonrası inactive
→ EndedAt set edilir
```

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
        📦 {{ overLimitInfo().excess }} fazla ürününüz var. 
        Yeni ürün eklemek için planınızı yükseltin veya mevcut ürünleri silin.
      </span>
      <p-button label="Pro'ya Geç" size="small" (onClick)="upgrade()" />
    </div>
  </p-message>
}
```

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
POST /api/platform/subscriptions
     → Yeni subscription + ilk period oluştur

POST /api/platform/subscriptions/{id}/renew
     → Sonraki period'u oluştur

POST /api/platform/subscriptions/{id}/record-payment
     → Ödeme kaydet

POST /api/platform/subscriptions/{id}/upgrade
     → Plan değiştir (limitler anında güncellenir)

POST /api/platform/subscriptions/{id}/extend-grace
     → Grace period uzat

POST /api/platform/subscriptions/{id}/cancel
     → İptal (hemen veya dönem sonunda)

POST /api/platform/subscriptions/{id}/reactivate
     → Suspended subscription'ı reaktive et
```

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

**What:** Domain entity'leri oluştur. `GetCurrentStatus()` ve `GetAccessLevel()` metodları Subscription üzerinde.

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

### Step 5: Application - Configuration & Services
**Files:**
- `backend/Application/Common/Models/SubscriptionOptions.cs` (NEW)
- `backend/Application/Common/Interfaces/ISubscriptionLimitService.cs` (NEW)
- `backend/Application/Common/Interfaces/ISubscriptionStatusService.cs` (NEW)
- `backend/Infrastructure/Services/SubscriptionLimitService.cs` (NEW)
- `backend/Infrastructure/Services/CachedSubscriptionStatusService.cs` (NEW)
- `backend/Infrastructure/Authentication/JwtClaimTypes.cs` (UPDATE - subscription claims)
- `backend/Infrastructure/Authentication/ClaimsPrincipalExtensions.cs` (UPDATE - subscription extensions)
- `backend/Infrastructure/Authentication/JwtTokenService.cs` (UPDATE - embed subscription in token)
- `backend/Infrastructure/DependencyInjection.cs` (UPDATE)

**What:** 
- Configuration binding
- Limit service (plan-based limits)
- **Cached status service with IDistributedCache (NOT IMemoryCache!)**
- **AddDistributedMemoryCache() for development (Redis-ready interface)**
- **JWT claims for subscription status (no DB hit per request)**
- **Event-driven cache invalidation via MediatR**

**Testing:** DI çalışıyor, cache hit/miss logları görünüyor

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

### Step 7: Application - Queries
**Files:**
- `backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs`
- `backend/Application/Subscriptions/GetCurrentStatus/GetCurrentStatusQuery.cs`
- `backend/Application/Subscriptions/GetAlerts/GetSubscriptionAlertsQuery.cs`
- `backend/Application/Subscriptions/GetUsage/GetUsageQuery.cs` (NEW)

**What:** Query handler'lar

---

### Step 8: Application - Commands + Cache Invalidation Events
**Files:**
- `backend/Application/Subscriptions/Events/SubscriptionStatusChangedEvent.cs` (NEW)
- `backend/Application/Subscriptions/Events/InvalidateSubscriptionCacheHandler.cs` (NEW)
- `backend/Application/Subscriptions/Create/CreateSubscriptionCommand.cs`
- `backend/Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs`
- `backend/Application/Subscriptions/Renew/RenewSubscriptionCommand.cs`
- `backend/Application/Subscriptions/Upgrade/UpgradeSubscriptionCommand.cs`
- `backend/Application/Subscriptions/ExtendGrace/ExtendGraceCommand.cs`
- `backend/Application/Subscriptions/Cancel/CancelSubscriptionCommand.cs`
- `backend/Application/Subscriptions/Reactivate/ReactivateSubscriptionCommand.cs` (NEW)

**What:** 
- Command handler'lar
- **MediatR event: `SubscriptionStatusChangedEvent`**
- **Her status değişikliğinde cache invalidate**
- RecordPayment, Upgrade, Cancel, Reactivate → event publish

---

### Step 9: Application - Limit Checks Integration
**Files:**
- `backend/Application/Stores/Create/CreateStoreCommand.cs` (UPDATE)
- `backend/Application/Products/Create/CreateProductCommand.cs` (UPDATE)
- `backend/Application/Users/Create/CreateUserCommand.cs` (UPDATE)

**What:** `ISubscriptionLimitService` inject et, limit kontrolü ekle

**Testing:** Limit aşılınca 403 dönüyor

---

### Step 10: API - Middleware (JWT-First, Optimized)
**Files:**
- `backend/Api/Middleware/SubscriptionStatusMiddleware.cs` (NEW)
- `backend/Api/Extensions/SubscriptionMiddlewareExtensions.cs` (NEW)
- `backend/Api/Program.cs` (UPDATE)

**What:** 
- **JWT-first approach:** Token'daki claim'lerden status oku (0 DB hit)
- **Fallback:** Claim expired ise cached service'e git
- Response header'lar: `X-Subscription-Status`, `X-Access-Level`
- 402 (Payment Required) for Inactive
- 403 (Forbidden) for Suspended + write operation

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

### Step 14: Frontend - Subscription Store
**Files:**
- `angular/src/app/core/state/subscription.store.ts` (NEW)

**What:** Subscription status, access level, computed signals

---

### Step 15: Frontend - HTTP Interceptor
**Files:**
- `angular/src/app/core/interceptors/subscription-status.interceptor.ts` (NEW)
- `angular/src/app/app.config.ts` (UPDATE)

**What:** 402/403 handling, header parsing, redirect logic

---

### Step 16: Frontend - Banner Component
**Files:**
- `angular/src/app/core/components/subscription-banner/subscription-banner.ts` (NEW)
- `angular/src/app/core/components/subscription-banner/subscription-banner.html` (NEW)
- `angular/src/app/core/layout/app-shell/app-shell.html` (UPDATE)

**What:** Global uyarı banner'ı

---

### Step 17: Frontend - Read-Only Directive
**Files:**
- `angular/src/app/shared/directives/subscription-required.directive.ts` (NEW)

**What:** Suspended modda UI elementlerini disable et

---

### Step 18: Frontend - Payment Page
**Files:**
- `angular/src/app/features/subscription/payment/payment.ts` (NEW)
- `angular/src/app/features/subscription/payment/payment.html` (NEW)
- `angular/src/app/features/subscription/subscription.routes.ts` (NEW)
- `angular/src/app/app.routes.ts` (UPDATE)

**What:** Ödeme bilgileri sayfası (bank details, instructions)

---

### Step 19: Frontend - Usage Display
**Files:**
- `angular/src/app/features/admin/stores/stores.ts` (UPDATE)
- `angular/src/app/features/admin/products/products.ts` (UPDATE)
- `angular/src/app/features/admin/users/users.ts` (UPDATE)

**What:** Limit progress bar'ları, "X / Y kullanıldı" gösterimi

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

| Karar | Seçim | Sebep |
|-------|-------|-------|
| **Trial** | 30 gün, tüm planlar aynı | Basit, config'den değiştirilebilir |
| **Grace** | 7 gün | Standart |
| **Suspension** | 30 gün (read-only) | Kullanıcı verisine erişebilsin |
| **Inactive** | Payment-only | Full block değil, her zaman ödeme yapabilsin |
| **Feature Gating** | Config-based limits + Explicit injection | Test edilebilir, override edilebilir |
| **Limit Downgrade** | Grandfather Clause | Veri kaybı yok, yeni ekleme bloklu |
| **Status Caching** | JWT Claims + IDistributedCache (5 dk) | Her istekte DB yok, event-driven invalidation, Redis-ready |
| **Limit Storage** | appsettings.json | Basit, genellikle yeterli |
| **Custom Limits** | YOK (v1'de) | İleride enterprise için eklenebilir |
| **Fiyatlandırma** | appsettings.json | Basit, yeterli |
| **External ID'ler** | YOK | Şu an gerek yok |
| **IdempotencyKey** | YOK | Manuel giriş, SuperAdmin dikkatli |
| **PaymentStatus** | YOK | Hep completed (manuel giriş) |
| **Currency** | YOK (TRY varsayılır) | Tek para birimi |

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
✅ Frontend banner'ları çalışıyor  
✅ Frontend read-only modu çalışıyor  
✅ Dashboard subscription health gösteriyor  
✅ Usage/limits frontend'de görünüyor  
✅ Mevcut veriler migrate edildi  
✅ Kod derleniyor

---

## Rollback

1. Eski Tenant subscription alanları duruyor
2. Eski PaymentHistory tablosu duruyor
3. Down migration yeni tabloları siler
4. Middleware kaldırılır → eski davranış
5. Kod revert = eski sistem

---

## Gemini Review'den Alınan Aksiyonlar

| Öneri | Aksiyon |
|-------|---------|
| Period Çakışması Kontrolü | ✅ CreateSubscriptionPeriod validator'a eklendi |
| Feature Gating | ✅ Bu planda detaylı eklendi |
| Fatura Numarası | ❌ Manual, harici kesilecek (InvoiceUrl yeterli) |
| Kısmi Ödeme | ❌ "Kısmi ödeme yoktur" kuralı, ya tam ya hiç |
| CurrentPlan vs Snapshot | ✅ Subscription.Plan = genel niyet, Period.Snapshot = aktif haklar |
| **Performans (Caching)** | ✅ JWT Claims + IDistributedCache hybrid, event-driven invalidation, Redis-ready |
| **Limit Downgrade** | ✅ Grandfather Clause pattern: mevcut veri korunur, yeni ekleme bloklu |

---
