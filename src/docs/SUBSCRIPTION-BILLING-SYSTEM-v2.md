# Subscription & Billing System — v2

**Status:** ✅ IMPLEMENTED (March 2026) — ⚠️ Production-blocking TODOs remain (see Pre-Production Checklist below)
**Önceki Sürüm:** [SUBSCRIPTION-BILLING-SYSTEM-v1.md](./SUBSCRIPTION-BILLING-SYSTEM-v1.md) — referans olarak saklandı.

---

## v1 → v2 Farkı

| Başlık                      | v1                                                               | v2                                           |
| --------------------------- | ---------------------------------------------------------------- | -------------------------------------------- |
| **RecordPayment tarihleri** | Fair Billing — sistem otomatik hesaplar (PeriodCount multiplier) | Explicit — çağıran verir (form veya webhook) |
| **Ödeme akışı**             | Sadece Manuel (SuperAdmin)                                       | Manuel + Online (iyzico / provider)          |
| **Provider entegrasyonu**   | Yok                                                              | IPaymentProvider interface, IyzicoService    |
| **BillingProvider**         | Yok                                                              | Tenant'ta Manual/Online enum                 |
| **ProviderSubscriptionId**  | Yok                                                              | Subscription entity'de                       |
| **ProviderTransactionId**   | Yok                                                              | Payment entity'de                            |
| **PaymentMethod**           | Manual / BankTransfer / CreditCard                               | Manual / BankTransfer / **OnlinePayment**    |
| **Webhook handler**         | Yok                                                              | HandlePaymentWebhookCommand                  |
| **Checkout**                | Yok                                                              | CreateCheckoutCommand → iyzico URL           |

---

## Tasarım Prensipleri

1. **Provider işi yapıyor, biz ayna** — iyzico/Stripe subscription lifecycle'ını yönetir; backend sadece webhook'a göre kendi veritabanını günceller.
2. **Status = Computed** — Hiçbir zaman veritabanında saklanmaz, her seferinde hesaplanır.
3. **1 ödeme = 1 period (istisnalar var)** — Tarihler her zaman dışarıdan gelir. Normal ödemelerde her zaman yeni period oluşturulur. `IsSupplementary=true` olan ödemelerde ise mevcut aktif period'a ek ödeme olarak kaydedilir; yeni period oluşturulmaz.
4. **Idempotent webhook** — ProviderTransactionId üzerinden duplicate kontrolü; aynı event iki kez işlenmez.
5. **"Zombi Abonelik Yok"** — Tenant'ın birden fazla tarihsel subscription'ı olabilir; aynı anda sadece 1 AKTIF (EndedAt=null) olabilir. Eski subscription ASLA reaktive edilmez; yeni subscription oluşturulur.
6. **Grandfather Clause** — Downgrade'de mevcut veriler silinmez; sadece yeni ekleme bloklanır.
7. **Soft Lock** — Kullanıcı hiçbir zaman tamamen engellenmez; ödeme sayfasına her zaman erişebilir.

---

## Mimari

```
IPaymentProvider (Application/Common/Interfaces/Billing/)
        │
        │ implements
        ▼
IyzicoService (Infrastructure/Services/Payment/)
        │
        ├─ CreateCheckoutAsync → iyzico checkout form URL döner
        └─ ValidateWebhook     → HMAC-SHA256 doğrular, ProviderEvent döner
```

**Provider akışı:**

```
TenantAdmin
    │
    │ POST /api/subscriptions/checkout
    ▼
CreateCheckoutCommand
    │
    │ IPaymentProvider.CreateCheckoutAsync
    ▼
iyzico (hosted payment page)
    │
    │ kullanıcı ödüyor
    ▼
iyzico → POST /api/webhooks/payment
    │
    ▼
PaymentWebhooks endpoint
    │
    │ IPaymentProvider.ValidateWebhook (HMAC-SHA256)
    ▼
HandlePaymentWebhookCommand
    │
    ├─ PaymentSucceeded  → RecordPaymentCommand (period oluştur, payment kaydet)
    ├─ PaymentFailed     → Sadece log
    ├─ SubscriptionCanceled → subscription.EndedAt = today (anında iptal)
    ├─ PlanChanged       → subscription.Plan = newPlan (inline mutation, CQRS bypass — bkz. Bilinen Sınırlamalar)
    └─ Unknown / diğer  → Warning log
```

---

## Entity Modeli

### Tenant (Güncellendi)

```csharp
public class Tenant : FullAuditableEntity<int>, IMayBelongToTenant
{
    // ... mevcut alanlar ...

    /// <summary>
    /// Manual = SuperAdmin ödeme kaydeder.
    /// Online = iyzico/Stripe subscription yönetir.
    /// </summary>
    public BillingProvider BillingProvider { get; set; } = BillingProvider.Manual;

    /// <summary>
    /// Provider tarafındaki müşteri kimliği.
    /// iyzico: buyerId. Set edilince checkout'ta tekrar kullanılır.
    /// </summary>
    public string? ProviderCustomerId { get; set; }
}
```

### Subscription (Güncellendi)

```csharp
public class Subscription : BaseAuditableEntity<int>
{
    public int TenantId { get; set; }
    public SubscriptionPlan Plan { get; set; }
    public BillingCycle BillingCycle { get; set; }
    public DateOnly StartedAt { get; set; }
    public DateOnly? EndedAt { get; set; }          // NULL = aktif
    public string? CancellationReason { get; set; }

    /// <summary>
    /// Provider tarafındaki abonelik kimliği.
    /// iyzico: subscriptionReferenceCode.
    /// Webhook geldiğinde bu ID üzerinden Subscription bulunur.
    /// Unique filtered index: WHERE ProviderSubscriptionId IS NOT NULL
    /// </summary>
    public string? ProviderSubscriptionId { get; set; }

    public ICollection<SubscriptionPeriod> Periods { get; set; } = [];
}
```

### Payment (Güncellendi)

```csharp
public class Payment : BaseAuditableEntity<int>
{
    public int TenantId { get; set; }
    public int? SubscriptionPeriodId { get; set; }
    public decimal Amount { get; set; }             // Billing currency (TRY)
    public DateTimeOffset PaidAt { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public string? TransactionReference { get; set; }  // Bank dekont no
    public string? InvoiceUrl { get; set; }
    public string? Notes { get; set; }

    /// <summary>
    /// Online ödeme işlem kimliği (iyzico paymentTransactionId).
    /// Webhook idempotency kontrolü için kullanılır.
    /// Unique index: WHERE ProviderTransactionId IS NOT NULL
    /// </summary>
    public string? ProviderTransactionId { get; set; }

    public SubscriptionPeriod? Period { get; set; }
}
```

### SubscriptionPeriod (Değişmedi)

```csharp
public class SubscriptionPeriod : BaseAuditableEntity<int>
{
    public int SubscriptionId { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public DateOnly GracePeriodEnd { get; set; }
    public decimal Amount { get; set; }
    public SubscriptionPlan PlanSnapshot { get; set; }  // Immutable, set once
    public bool IsTrial { get; set; }

    public IReadOnlyCollection<Payment> Payments { get; set; } = [];
}
```

---

## Enum'lar

```csharp
// Domain/Tenants/BillingProvider.cs
public enum BillingProvider
{
    Manual = 0,   // SuperAdmin manuel ödeme kaydeder
    Online = 1,   // Provider (iyzico/Stripe) yönetir
}

// Domain/Subscriptions/BillingCycle.cs
public enum BillingCycle
{
    Monthly = 1,
    Yearly = 12,
}

// Domain/Payments/PaymentMethod.cs
public enum PaymentMethod
{
    Manual = 0,         // SuperAdmin girişi (nakit)
    BankTransfer = 1,   // Havale/EFT — banka dekontuyla eşleştirilir
    OnlinePayment = 2,  // Provider (iyzico/Stripe) — ProviderTransactionId zorunlu
}

// Application/Common/Interfaces/Billing/IPaymentProvider.cs
public enum ProviderEventType
{
    Unknown = 0,
    PaymentSucceeded,
    PaymentFailed,
    SubscriptionCanceled,
    PlanChanged,
}
```

---

## RecordPaymentCommand — v1 → v2 Değişikliği

### v1 (Fair Billing — Kaldırıldı)

```csharp
// ❌ v1 — tarihler sistem tarafından hesaplanıyordu
public record RecordPaymentCommand(
    int TenantId,
    decimal Amount,
    int PeriodCount,        // 1=1ay, 3=3ay, 12=yıllık
    PaymentMethod PaymentMethod,
    string? TransactionReference = null,
    string? Notes = null
);
// Handler içinde Fair Billing algoritması: lastPaidPeriod → gap hesabı → start/end
```

### v2 (Explicit Dates — Güncel)

```csharp
// ✅ v2 — tarihler her zaman dışarıdan gelir
public record RecordPaymentCommand(
    int TenantId,
    decimal Amount,
    DateOnly PeriodStart,           // SuperAdmin form veya webhook
    DateOnly PeriodEnd,             // SuperAdmin form veya webhook
    PaymentMethod PaymentMethod,
    bool IsSupplementary = false,   // true → mevcut period'a ek ödeme; yeni period oluşturulmaz
    string? TransactionReference = null,
    string? Notes = null,
    string? ProviderTransactionId = null  // Online ödemede zorunlu
);
```

**Neden?**

- SuperAdmin tarih seçer → form'dan gelir, sistem hesaplamaz.
- Online ödeme → Webhook'tan gelir, provider hesaplar.
- Her iki durumda da tarihler açık ve doğrulanabilir.
- v1'deki grace period / gap hesabı karmaşıklığı tamamen kalktı.

**Handler'ın Yaptıkları:**

1. ProviderTransactionId varsa duplicate kontrolü (idempotency)
2. TransactionReference varsa tenant bazında duplicate kontrolü
3. Aktif subscription'ı bul (EndedAt = null)
4. **Normal ödeme (`IsSupplementary=false`):**
   - Period çakışması kontrolü → `PeriodOverlap` hatası
   - Payment kaydı oluştur
   - Yeni Period oluştur (`subscription.CreatePeriodForPayment`)
5. **Ek ödeme (`IsSupplementary=true`):**
   - Bugünün tarihine göre aktif period'u bul
   - Aktif period yoksa → `SupplementaryPeriodNotFound` hatası
   - Payment kaydı oluştur, mevcut period'a bağla (yeni period oluşturulmaz)
6. `SubscriptionStatusChangedEvent` yayınla (cache invalidation)

---

## IPaymentProvider Arayüzü

```csharp
// Application/Common/Interfaces/Billing/IPaymentProvider.cs
public interface IPaymentProvider
{
    /// <summary>
    /// Provider'da checkout oturumu oluşturur.
    /// Returns: Kullanıcının yönlendirileceği ödeme formu içeriği veya URL.
    /// </summary>
    Task<Result<string>> CreateCheckoutAsync(
        CheckoutRequest request,
        CancellationToken ct = default);

    /// <summary>
    /// Webhook payload'ını doğrular ve normalleştirir.
    /// Her provider kendi imza başlığını headers dict'ten seçer:
    ///   iyzico → "X-Iyzico-Signature"
    ///   Stripe → "Stripe-Signature"
    /// </summary>
    Result<ProviderEvent> ValidateWebhook(
        string payload,
        IReadOnlyDictionary<string, string> headers);
}

public sealed record CheckoutRequest(
    int TenantId,
    string CustomerEmail,
    string CustomerName,
    SubscriptionPlan Plan,
    BillingCycle BillingCycle
);

public sealed record ProviderEvent(
    ProviderEventType Type,
    string ProviderSubscriptionId,
    string? ProviderTransactionId,
    int TenantId,
    decimal? AmountPaid,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    string? NewPlanId      // PlanChanged için
);
```

---

## IyzicoService

```csharp
// Infrastructure/Services/Payment/IyzicoService.cs
public sealed class IyzicoService(
    HttpClient http,
    IOptions<IyzicoOptions> options,
    ILogger<IyzicoService> logger
) : IPaymentProvider
{
    // CreateCheckoutAsync:
    //   1. TenantId'yi conversationId olarak kodla: "tenant-{id}"
    //   2. Plan → reference code: "KUYUMSMART-{PLAN}-{CYCLE}"
    //   3. POST /v2/subscription/checkoutform/initialize
    //   4. Authorization: "IYZWSv2 {base64(apiKey:hmac(requestBody))}" header
    //   5. checkoutFormContent HTML döner

    // ValidateWebhook:
    //   1. "X-Iyzico-Signature" header'ını al
    //   2. HMAC-SHA256(secretKey, payload) → base64 ile karşılaştır
    //   3. EventType mapping:
    //      SUBSCRIPTION_ORDER_SUCCESS → PaymentSucceeded
    //      SUBSCRIPTION_ORDER_FAILURE → PaymentFailed
    //      SUBSCRIPTION_CANCEL       → SubscriptionCanceled
    //      SUBSCRIPTION_UPGRADED / SUBSCRIPTION_DOWNGRADED → PlanChanged
    //      diğer → Unknown
    //   4. TenantId: conversationId'den parse: "tenant-123" → 123
    //   5. Validate: tenantId > 0, aksi hâlde Result.Failure
}
```

### IyzicoOptions

```csharp
// Application/Common/Options/IyzicoOptions.cs
public sealed class IyzicoOptions
{
    public const string SectionName = "Iyzico";
    public string ApiKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;  // user-secrets veya env variable!
    public string BaseUrl { get; set; } = string.Empty;
    public string CallbackUrl { get; set; } = string.Empty;
}
```

**Konfigürasyon (appsettings.json — güvenli alan):**

```json
"Iyzico": {
  "BaseUrl": "https://sandbox-api.iyzipay.com",
  "CallbackUrl": "https://app.kuyumsmart.com/api/subscriptions/callback"
}
```

**Güvenli alanlar (user-secrets / env variable):**

```bash
dotnet user-secrets set "Iyzico:ApiKey" "<key>" --project Api/Api.csproj
dotnet user-secrets set "Iyzico:SecretKey" "<secret>" --project Api/Api.csproj
```

**Startup Validation (IyzicoOptionsValidator):**

- Development: `ValidateOnStart()` kaydedilmez → key olmadan sunucu açılır (local geliştirme)
- Production/Staging: `ValidateOnStart()` aktif → key eksikse uygulama açılmaz

---

## Commands

### CreateCheckoutCommand

```csharp
// Application/Subscriptions/Checkout/CreateCheckoutCommand.cs
public sealed record CreateCheckoutCommand(
    SubscriptionPlan Plan,
    BillingCycle BillingCycle
) : ICommand<string>;

// Handler:
//   1. currentUser.TenantId null ise → CheckoutNoTenantContext
//   2. currentUser.Email boşsa → CheckoutEmailRequired
//   3. Zaten aktif abonelik varsa → TenantAlreadyHasActiveSubscription
//   4. Tenant'ı yükle → bulunamazsa CheckoutTenantNotFound
//   5. IPaymentProvider.CreateCheckoutAsync → URL/HTML döner

// Validator (ayrı dosya):
public class CreateCheckoutCommandValidator : AbstractValidator<CreateCheckoutCommand>
{
    public CreateCheckoutCommandValidator()
    {
        RuleFor(x => x.Plan).IsInEnum();
        RuleFor(x => x.BillingCycle).IsInEnum();
    }
}
```

**Auth:** TenantAdminOrSuperAdminPolicy

### HandlePaymentWebhookCommand

```csharp
// Application/Subscriptions/Webhook/HandlePaymentWebhookCommand.cs
public sealed record HandlePaymentWebhookCommand(ProviderEvent Event) : ICommand;

// Handler routing (switch expression — NOT switch/case):
// PaymentSucceeded     → RecordPaymentCommand (period oluştur) + idempotency guard
// PaymentFailed        → Warning log, success döner (provider retry yok)
// SubscriptionCanceled → subscription.EndedAt = today (anında iptal)
// PlanChanged          → subscription.Plan = newPlan (inline mutation, CQRS bypass)
// Unknown / diğer     → Warning log, success döner
```

**Kritik:** Webhook endpoint her zaman `200 OK` (veya `500` handler failure) döner — iyzico yeniden denemesi için.

**SubscriptionCanceled notu:** Handler doğrudan `subscription.EndedAt = today` yazar; `CancelSubscriptionCommand` dispatch edilmez. `GetStatusSnapshot` `EndedAt.HasValue` kontrolü yaptığından tenant anında `Inactive` olur.

**PlanChanged notu:** `UpgradeSubscriptionCommand` dispatch edilmez; `subscription.Plan` inline olarak güncellenir. Validation pipeline (FluentValidation davranışı) atlanır — bu kasıtlı, provider webhook'tan gelen planlar zaten doğrulanmıştır.

---

## API Endpoints

### Yazma (Sadece SuperAdmin) — Manuel Akış

```
POST /api/subscriptions
     → Yeni subscription oluştur (CancelSubscription ile kapatılmış tenant için yeni kayıt)
     → Body: { tenantId, plan, billingCycle, isTrial? }

POST /api/subscriptions/record-payment
     → Manuel ödeme kaydet (nakit/havale)
     → Body: { tenantId, amount, periodStart, periodEnd, paymentMethod, transactionReference? }
     → PaymentMethod: Manual veya BankTransfer

POST /api/subscriptions/upgrade
     → Plan VE/VEYA billing cycle değiştir
     → CRITICAL: Billing cycle değişikliği için de bu endpoint kullanılır

POST /api/subscriptions/cancel
     → Aboneliği sonlandır (EndedAt set et)
```

### Online Akış (TenantAdmin + SuperAdmin)

```
POST /api/subscriptions/checkout
     → Checkout oturumu başlat
     → Body: { plan, billingCycle }
     → Returns: { checkoutFormContent: "..." } veya { checkoutUrl: "..." }
     → Auth: TenantAdminOrSuperAdminPolicy
     → Middleware whitelist: erişim abonelik durumundan bağımsız
```

### Webhook (Public — Sadece İmza Doğrulaması)

```
POST /api/webhooks/payment
     → Provider'dan gelen webhook
     → Auth: YOK (AllowAnonymous) — HMAC-SHA256 ile doğrulanır
     → Body: raw JSON, Content-Type kontrolü yok
     → Headers: imza başlığı (X-Iyzico-Signature)
     → 200 OK → işlendi
     → 400 Bad Request → imza geçersiz
     → 500 Internal Server Error → handler başarısız (provider tekrar dener)
```

### Okuma (TenantAdmin + SuperAdmin)

```
GET /api/admin/subscriptions/tenant/{tenantId}
    → Subscription + periods + payments (detaylı)

GET /api/admin/subscriptions/status/{tenantId}
    → Status + AccessLevel + DaysUntilExpiry (hızlı kontrol)

GET /api/admin/subscriptions/alerts
    → Üstten yaklaşan kota/bitiş uyarıları

GET /api/admin/subscriptions/usage
    → Mevcut kullanım + plan limitleri (feature gating için)
```

---

## Webhook Güvenliği

```
POST /api/webhooks/payment

1. Request.EnableBuffering()
2. body = await ReadToEndAsync()
3. stream.Position = 0             ← CRITICAL: tekrar okunabilmesi için
4. headers = TryAdd döngüsüyle dict'e al (duplicate key'den korunmak için)
5. IPaymentProvider.ValidateWebhook(body, headers)
   └─ HMAC-SHA256(secretKey, body) → header imzasıyla karşılaştır
6. Başarıysıaysa → 400 Bad Request (⚠️ RFC 7807 ProblemDetails dönmez — anonymous object; bilinen eksiklik)
7. mediator.Send(new HandlePaymentWebhookCommand(event), ct)
8. Handler başarısızsa → 500 (iyzico tekrar dener)
9. Başarılıysa → 200
```

> **Güvenlik:** `CryptographicOperations.FixedTimeEquals` ile timing-attack-safe HMAC karşılaştırması yapılır.

---

## Subscription Status Hesabı (Değişmedi)

```
Subscription.GetStatusSnapshot(suspensionBufferDays, referenceDate)

EndedAt.HasValue && referenceDate >= EndedAt.Value?
    → Inactive (PaymentOnly)
    // Not: EndedAt bir gelecek tarih olabilir — o tarihe kadar status period'a göre hesap lanmaya devam eder

Aktif period yok?
    → Inactive (PaymentOnly)

Period ödenmemiş (IsTrial=false, Payments.Count=0)?
    → Inactive (PaymentOnly)

referenceDate <= PeriodEnd?
    → Active (Full)

referenceDate <= GracePeriodEnd?
    → Overdue (Full + banner)

referenceDate <= GracePeriodEnd + suspensionBufferDays?
    → Suspended (ReadOnly)

Diğer?
    → Inactive (PaymentOnly)
```

### Durum Tablosu

| Status        | Login | Görüntüle     | Düzenle | Yeni Ekle | Ödeme Sayfası  |
| ------------- | ----- | ------------- | ------- | --------- | -------------- |
| **Active**    | ✅    | ✅            | ✅      | ✅        | ✅             |
| **Overdue**   | ✅    | ✅            | ✅      | ✅        | ✅ (banner)    |
| **Suspended** | ✅    | ✅ (readonly) | ❌      | ❌        | ✅             |
| **Inactive**  | ✅    | ❌            | ❌      | ❌        | ✅ (sadece bu) |

### Zaman Çizelgesi

```
PeriodEnd     GracePeriodEnd   GracePeriodEnd+30
    │               │                │
    ▼               ▼                ▼
───[──Active──────][──Overdue──][──Suspended───][──Inactive──]
    full             full            readonly     payment only
                     banner
```

---

## Cache Sistemi (Değişmedi, Kısaca)

- `IDistributedCache` arayüzü → Development'ta in-memory, Production'da Redis
- Cache key: `subscription:status:{tenantId}`
- TTL: midnight UTC'ye kadar (durum geçişleri date-boundary'de olur)
- Event-driven invalidation: `SubscriptionStatusChangedEvent` → `InvalidateSubscriptionCacheHandler`
- Tetikleyenler: RecordPayment, Upgrade, Cancel, Reactivate

---

## DI Kaydı (Infrastructure)

```csharp
// Infrastructure/DependencyInjection.cs

// iyzico — tek kayıt, AddHttpClient hem typed client hem DI factory tanımlar
services.AddHttpClient<IPaymentProvider, IyzicoService>(client =>
{
    var baseUrl = configuration.GetSection($"{IyzicoOptions.SectionName}:BaseUrl").Value;
    if (!string.IsNullOrEmpty(baseUrl))
        client.BaseAddress = new Uri(baseUrl);
});

// Options
var iyzicoBuilder = services
    .AddOptions<IyzicoOptions>()
    .BindConfiguration(IyzicoOptions.SectionName);
if (!env.IsDevelopment())
    iyzicoBuilder.ValidateOnStart();
services.AddSingleton<IValidateOptions<IyzicoOptions>, IyzicoOptionsValidator>();
```

**Önemli:** `AddHttpClient<IPaymentProvider, IyzicoService>` — İKİ ayrı kayıt (`AddHttpClient<IyzicoService>` + `AddScoped<IPaymentProvider, IyzicoService>`) yapma; DI factory çakışması yaratır.

---

## Middleware Whitelist (SubscriptionStatusMiddleware)

Abonelik durumundan bağımsız her zaman erişilebilir path'ler:

```csharp
private static readonly string[] WhitelistedPaths =
[
    "/api/subscriptions/record-payment",
    "/api/subscriptions/checkout",         // ← v2'de eklendi
    "/api/webhooks",                       // ← v2'de eklendi (trailing slash yok)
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

---

## Edge Case'ler

### 1. Manuel Akış (SuperAdmin)

```
1. SuperAdmin → CreateSubscription (plan, billingCycle, isTrial?)
2. Tenant kullanmaya başlar
3. Ay sonu → SuperAdmin → RecordPaymentCommand(
       tenantId, amount,
       periodStart: 1 Mart,      ← form başlangıç tarihi (ay/yıl sayısı ile hesaplanır)
       periodEnd: 31 Mart,       ← frontend otomatik hesaplar (3 ay → 31 Mayıs vb.)
       paymentMethod: BankTransfer,
       transactionReference: "EFT-12345"
   )
4. Period oluşur, Payment kaydedilir, cache invalidate
```

**1b. Plan yükseltme fark ödemesi (Ek Ödeme):**

```
Tenant Basic → Pro yükseltildi (3 aylık dönem ortasında)
Fark tutarı için SuperAdmin:
    → RecordPaymentCommand(
           tenantId, amount: 150,   ← fark tutarı
           periodStart: <bugün>,    ← backend aktif periodu bulur, bu değerler ignored
           periodEnd: <bugün>,
           paymentMethod: BankTransfer,
           isSupplementary: true    ← yeni period oluşturulmaz!
       )
→ Aktif period'a ek payment eklenir
→ Period tarihleri değişmez
```

### 2. Online Akış (iyzico)

> **✨ Önemli:** `CreateCheckoutCommand`, aktif (`EndedAt=null`) abonelik varsa `TenantAlreadyHasActiveSubscription` hatası döner. Bu nedenle online tenantlar için önce `EndedAt`'i dolu bir abonelik oluşturulmalı (başlangıç kaydı), ya da `CreateCheckoutCommand` geçersiz bir abonelik olmadığında da çalışacak şekilde genişletilmelidir. Mevcut implementasyon **_SuperAdmin'in checkout öncesinde subscription oluşturmasını gerektirmez_** — sadece aktif abonelik **olmamalıdır**.

```
1. (SuperAdmin abonelik oluşturmadan önce tenant'ta aktif subscription bulunmamalı)
2. TenantAdmin → POST /api/subscriptions/checkout
   → CreateCheckoutCommand → IyzicoService.CreateCheckoutAsync
   → iyzico checkout form HTML döner
   → Frontend iframe veya redirect ile gösterir
3. Kullanıcı ödüyor
4. iyzico → POST /api/webhooks/payment (SUBSCRIPTION_ORDER_SUCCESS)
   → ValidateWebhook → HMAC doğrulama ✅
   → HandlePaymentWebhookCommand(PaymentSucceeded)
   → RecordPaymentCommand(
         tenantId: 123,          // conversationId'den parse
         amount: 299,            // webhookten (⚠️ null gelirse 0 yazılır — bkz. Bilinen Sınırlamalar)
         periodStart: 1 Mart,    // webhookten
         periodEnd: 31 Mart,     // webhookten
         paymentMethod: OnlinePayment,
         providerTransactionId: "TR-XYZ-123"
     )
5. Period oluşur, cache invalidate, kullanıcı aktif
```

### 3. İptal (iyzico)

```
iyzico → SUBSCRIPTION_CANCEL webhook
    → HandleCanceled → Subscription bul (ProviderSubscriptionId ile)
    → subscription.EndedAt = DateOnly.FromDateTime(DateTime.UtcNow)
    → SubscriptionStatusChangedEvent yayınla → cache invalidate
```

### 4. Plan Değişikliği (iyzico)

```
iyzico → SUBSCRIPTION_UPGRADED webhook
    → HandlePlanChanged
    → NewPlanId: "KUYUMSMART-PRO-MONTHLY"
    → ExtractPlanFromReferenceCode: "PRO" → SubscriptionPlan.Pro
    → subscription.Plan = SubscriptionPlan.Pro  (inline mutation)
    → SubscriptionStatusChangedEvent yayınla → cache invalidate
```

> **Not:** `UpgradeSubscriptionCommand` dispatch edilmez. Plan inline olarak güncellenir. Billing cycle değişmez — sadece plan güncellenir.

### 5. Duplicate Webhook (Idempotency)

```
iyzico aynı event'i iki kez gönderir (network retry)
    → HandlePaymentWebhookCommand → RecordPaymentCommand
    → duplicateExists = AnyAsync(p.ProviderTransactionId == "TR-XYZ-123")
    → true → PaymentErrors.DuplicatePayment
    → Handler idempotency guard devreye girer → Result.Success()
    → Webhook endpoint 200 döner — iyzico retry olmaz
```

**Implementation (HandlePaymentWebhookCommand):**

```csharp
var result = await mediator.Send(command, ct);

// Idempotent: same transaction already recorded — treat as success.
// Prevents infinite iyzico retry loops when the same event is delivered twice.
if (result.IsSuccess || result.Error.Code == PaymentErrors.DuplicatePayment.Code)
    return Result.Success();

return Result.Failure(result.Error);
```

### 6. Reactivation (Geri Dönen Müşteri)

```
Tenant #50: Subscription #101 kapatıldı (EndedAt set)

SuperAdmin:
    POST /api/subscriptions (yeni kayıt)
    → CreateSubscriptionCommand
    → Yeni Subscription #299 (EndedAt=null)

ASLA: #101'in EndedAt'ini NULL yapma
HER ZAMAN: Yeni subscription oluştur
Tenant verisi (ürünler, mağaza, kullanıcılar) korunur
```

### 7. Downgrade Grandfather Clause

```
Pro (1000 ürün, 500 mevcut) → Basic (100 ürün)

✅ Mevcut 500 ürün KORUNUR
✅ Mevcut ürünler görüntülenebilir/düzenlenebilir/silinebilir
❌ Yeni ürün EKLENEMEZ (500 > 100 limit)
❌ Otomatik silme YAPILMAZ
```

### 8. Period Çakışması (Overlap)

```
Mevcut period: 1 Mart – 31 Mart (aktif)
SuperAdmin yanlışlıkla yeniden kaydetmek istiyor: 15 Mart – 15 Nisan

→ RecordPaymentCommand (IsSupplementary=false)
→ Overlap kontrolü: 15 Mart ≤ 31 Mart → çakışma tespit edildi
→ Result.Failure(SubscriptionErrors.PeriodOverlap)
→ 409 Conflict döner, period oluşturulmaz

iyzico/Stripe: IsSupplementary=false ile gelir → overlap kontrolü devreye girer ✅
Ek ödemeler: IsSupplementary=true → overlap kontrolü yapılmaz ✅
```

---

## Feature Gating (Plan Limitleri)

```json
"Subscription": {
  "DefaultTrialDays": 30,
  "DefaultGracePeriodDays": 7,
  "SuspensionPeriodDays": 30,
  "PlanLimits": {
    "Basic":      { "MaxUsers": 1,  "MaxStores": 1,  "MaxProducts": 100,  "Features": ["BasicReports"] },
    "Pro":        { "MaxUsers": 5,  "MaxStores": 3,  "MaxProducts": 1000, "Features": ["BasicReports","AdvancedReports","BulkImport"] },
    "Enterprise": { "MaxUsers": -1, "MaxStores": -1, "MaxProducts": -1,   "Features": ["BasicReports","AdvancedReports","BulkImport","API","WhiteLabel"] }
  }
}
```

`-1` = Sınırsız.

Limit kontrolü `ISubscriptionLimitService` üzerinden komutlara inject edilir:

```csharp
// CreateProductCommand handler
var check = await limitService.CanAddProductAsync(tenantId, ct);
if (!check.IsAllowed)
    return Result.Failure<int>(SubscriptionErrors.ProductLimitReached(check.CurrentCount, check.MaxAllowed));
```

---

## Query Pattern (Kritik)

```csharp
// ✅ Aktif subscription — HER ZAMAN EndedAt filtresi
var sub = await dbContext.Subscriptions
    .Where(s => s.TenantId == tenantId && s.EndedAt == null)
    .Include(s => s.Periods)   // Take(1) KULLANMA — tüm period'ları yükle
    .SingleOrDefaultAsync(ct);

// ❌ Yanlış — zombi subscription gelebilir
var sub = await dbContext.Subscriptions
    .Where(s => s.TenantId == tenantId)
    .FirstOrDefaultAsync(ct);

// ❌ Yanlış — sadece son period'u yükler, status hesabı bozulur
.Include(s => s.Periods.OrderByDescending(p => p.PeriodStart).Take(1))
```

---

## Frontend (Angular)

### SubscriptionStore (Değişmedi)

```typescript
// core/state/subscription.store.ts
@Injectable({ providedIn: "root" })
export class SubscriptionStore {
  readonly #status = signal<SubscriptionStatus>("Inactive");
  readonly #accessLevel = signal<AccessLevel>("PaymentOnly");
  readonly #daysRemaining = signal<number | null>(null);
  readonly #isTrial = signal(false);

  readonly isReadOnly = computed(() => this.#accessLevel() === "ReadOnly");
  readonly isPaymentOnly = computed(() => this.#accessLevel() === "PaymentOnly");
  readonly canEdit = computed(() => this.#accessLevel() === "Full");
}
```

### HTTP Headers

Backend her API response'a bu header'ları ekler:

| Header                  | Değerler                                | Açıklama                   |
| ----------------------- | --------------------------------------- | -------------------------- |
| `X-Subscription-Status` | Active / Overdue / Suspended / Inactive | Hesaplanmış durum          |
| `X-Access-Level`        | Full / ReadOnly / PaymentOnly           | Erişim seviyesi            |
| `X-Days-Remaining`      | sayı veya yok                           | Durum değişimine kalan gün |
| `X-Is-Trial`            | true / false                            | Deneme dönemi mi           |

### Checkout Frontend Akışı

```typescript
// TenantAdmin checkout başlatır
checkout(plan: SubscriptionPlan, cycle: BillingCycle) {
  this.api.createCheckout({ plan, billingCycle: cycle }).subscribe({
    next: (response) => {
      // ✔️ Seçenek 1: Güvenli redirect (tercih edilen)
      window.location.href = response.checkoutUrl;

      // ✔️ Seçenek 2: Mevcut sayfada iframe olarak göster (DomSanitizer zorunlu)
      // this.sanitizedForm = this.sanitizer.bypassSecurityTrustHtml(response.checkoutFormContent);
      // Template: <div [innerHTML]="sanitizedForm"></div>

      // ❌ YANLIŞ: window.open() + document.write()
      // XSS riski, Angular change detection bypass, popup blocker
    },
    error: (err) => this.msg.error(err.detail)
  });
}
```

### paidUntilDate Hesabı

UI'da "kaç aylığa ödendi" göstermek için:

```typescript
paidUntilDate = computed(() => {
  const sub = this.subscription();
  const paidPeriods = sub?.periods?.filter((p) => !p.isTrial) ?? [];
  if (!paidPeriods.length) return null;

  return paidPeriods.reduce((latest, current) =>
    new Date(current.periodEnd) > new Date(latest.periodEnd) ? current : latest,
  ).periodEnd;
});
```

### Tarih Formatlama (Local Timezone)

```typescript
// ❌ Yanlış — UTC dönüşümü gün kaymasına neden olur (Türkiye UTC+3)
toISOString().split('T')[0]

// ✅ Doğru — yerel takvimden alır
private formatLocalDate(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}
```

---

## Migrations

```bash
# Yeni alanlar için migration:
# - Tenant.BillingProvider (default Manual)
# - Tenant.ProviderCustomerId
# - Subscription.ProviderSubscriptionId (unique filtered index)
# - Payment.ProviderTransactionId (unique filtered index)

cd src
dotnet ef migrations add AddPaymentProviderFields \
  --project backend/Infrastructure \
  --startup-project backend/Api \
  --output-dir Data/Migrations
dotnet ef database update \
  --project backend/Infrastructure \
  --startup-project backend/Api
```

---

## ⚠️ Pre-Production Checklist

Bu maddeler production'a geçmeden önce tamamlanmalıdır:

| #   | Öncelik    | Dosya                            | Açıklama                                                                                                                                      |
| --- | ---------- | -------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| 1   | 🔴 KRİTİK  | `IyzicoService.cs`               | Gerçek müşteri ad/soyadı toplanmalı (şu an hardcoded `"."`)                                                                                   |
| 2   | 🔴 KRİTİK  | `IyzicoService.cs`               | Gerçek GSM numarası toplanmalı (şu an `"+905000000000"`)                                                                                      |
| 3   | 🟡 ÖNEMLİ  | `IyzicoService.cs`               | Gerçek fatura adresi (`BillingAddress`) toplanmalı (şu an `"N/A"`)                                                                            |
| 4   | 🟡 ÖNEMLİ  | `HandlePaymentWebhookCommand.cs` | `AmountPaid == null` için guard veya warning log eklenmeli (şu an `?? 0` ile sıfır tutarlı payment kaydı oluşuyor)                            |
| 5   | 🟢 GELECEK | Yeni servis                      | Webhook missed/out-of-order event reconciliation: Hangfire gibi bir background job ile provider API'dan subscription durumu düzenli çekilmeli |

Bu verileri toplamak için Tenant profil akışının genişletilmesi önerilir (`POST /api/settings/billing-profile`).

---

## Bilinen Sınırlamalar

- **HandleCanceled/HandlePlanChanged CQRS bypass:** Bu webhook eventleri validation pipeline'ı (FluentValidation) atlar ve doğrudan DbContext'e yazar. Şimdilik kabul edilebilir — provider webhook'tan gelen veriler zaten iyzico tarafından doğrulanmıştır.

- **Replay-attack koruması yok:** Webhook endpoint HMAC imzasını doğrular fakat timestamp/nonce bazlı replay koruması yoktur. Yakalanmış bir geçerli webhook yeniden gönderilebilir — ProviderTransactionId idempotency guard tekrar ödeme oluşturulmasını engeller ama diğer event tipleri (Cancel, PlanChanged) etkilenebilir.

- **`BillingCycle` sayısal değerleri:** `Monthly = 1`, `Yearly = 12`. Herhangi bir code path `(int)billingCycle` değerini ay sayısı olarak kullanıyorsa bu implicit contract'tır. Eklenecek yeni dönemler (örn. `Quarterly = 3`) aynı pattern'ı takip etmelidir.

---

## Dosya Envanteri

### Yeni Dosyalar (v2)

| Dosya                                                                  | Açıklama              |
| ---------------------------------------------------------------------- | --------------------- |
| `Domain/Tenants/BillingProvider.cs`                                    | Manual/Online enum    |
| `Application/Common/Interfaces/Billing/IPaymentProvider.cs`            | Provider arayüzü      |
| `Application/Common/Options/IyzicoOptions.cs`                          | iyzico config         |
| `Application/Common/Options/IyzicoOptionsValidator.cs`                 | Startup validation    |
| `Application/Subscriptions/Checkout/CreateCheckoutCommand.cs`          | Checkout oturumu      |
| `Application/Subscriptions/Checkout/CreateCheckoutCommandValidator.cs` | Validator             |
| `Application/Subscriptions/Webhook/HandlePaymentWebhookCommand.cs`     | Webhook router        |
| `Infrastructure/Services/Payment/IyzicoService.cs`                     | iyzico implementasyon |
| `Api/Endpoints/PaymentWebhooks.cs`                                     | Webhook endpoint      |

### Güncellenen Dosyalar (v2)

| Dosya                                                                      | Değişiklik                                                                                                                            |
| -------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| `Domain/Tenants/Tenant.cs`                                                 | BillingProvider, ProviderCustomerId eklendi                                                                                           |
| `Domain/Subscriptions/Subscription.cs`                                     | ProviderSubscriptionId eklendi                                                                                                        |
| `Domain/Payments/Payment.cs`                                               | ProviderTransactionId eklendi                                                                                                         |
| `Domain/Payments/PaymentMethod.cs`                                         | OnlinePayment = 2 eklendi                                                                                                             |
| `Application/Subscriptions/RecordPayment/RecordPaymentCommand.cs`          | PeriodCount kaldırıldı, PeriodStart/PeriodEnd/ProviderTransactionId eklendi; IsSupplementary, overlap kontrolü, ek ödeme yolu eklendi |
| `Application/Subscriptions/RecordPayment/RecordPaymentCommandValidator.cs` | ProviderTransactionId validation (OnlinePayment için)                                                                                 |
| `Domain/Payments/Payment.cs`                                               | IsSupplementary bool özelliği eklendi                                                                                                 |
| `Domain/Subscriptions/SubscriptionErrors.cs`                               | PeriodOverlap, SupplementaryPeriodNotFound hataları eklendi                                                                           |
| `Domain/Subscriptions/SubscriptionErrors.cs`                               | Checkout error'ları eklendi                                                                                                           |
| `Infrastructure/DependencyInjection.cs`                                    | IPaymentProvider DI, koşullu ValidateOnStart                                                                                          |
| `Infrastructure/Data/Configurations/SubscriptionConfiguration.cs`          | ProviderSubscriptionId unique index                                                                                                   |
| `Api/Endpoints/Subscriptions.cs`                                           | Checkout endpoint                                                                                                                     |
| `Api/Middleware/SubscriptionStatusMiddleware.cs`                           | Whitelist güncellendi                                                                                                                 |
| `angular/.../subscription-view.ts`                                         | Explicit date pickers → başlangıç tarihi + ay/yıl sayısı; IsSupplementary checkbox; computedPeriodEnd                                 |
| `angular/.../subscription.utils.ts`                                        | OnlinePayment label                                                                                                                   |

---

**Son Güncelleme:** Mart 2026 | **Hedef:** .NET 10 / C# 14 / Angular 21

> **v2.1:** `Payment.IsSupplementary`, period overlap kontrolü, frontend ay/yıl hesaplayıcı eklendi.
