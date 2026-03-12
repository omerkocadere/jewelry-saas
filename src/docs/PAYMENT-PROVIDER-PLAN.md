# KuyumSmart — Ödeme Sağlayıcı Entegrasyon Planı

> **Tarih:** 2026-03-12
> **Durum:** Draft
> **Felsefe:** Provider işi yapıyor, biz sadece ayna. Basitlik her şeyin üstünde.

---

## Yaklaşım

Ödeme sağlayıcısı (iyzico, Stripe, vs.) subscription lifecycle'ı YÖNETİR:

- Ödeme alma, retry, cancel, upgrade, downgrade, tahsilat.

**Biz sadece:**

1. Checkout başlat → kullanıcıyı sağlayıcıya yönlendir
2. Webhook al → DB'deki durumu güncelle (status mirror)
3. Middleware → DB'deki duruma bakarak erişim ver/kes

Bu kadar. **Cancel etme, upgrade etme, period hesaplama gibi iş mantığını biz yazmıyoruz.** Provider yapıyor, bize webhook ile bildiriyor.

### Manuel Ödeme Yolu (Mevcut)

SuperAdmin nakit/havale kaydeder → period oluşur → erişim verilir.
Bu yol aynen kalıyor, değişmiyor. RecordPaymentCommand sadece sadeleştirilecek (PeriodCount, IsSupplementary kaldırılacak).

---

## Sağlayıcı Kararı

| Senaryo                 | Sağlayıcı  | Neden                                  |
| ----------------------- | ---------- | -------------------------------------- |
| Türkiye                 | **iyzico** | Türk şirket, TRY, yasal uyumluluk      |
| Yurtdışı (şimdilik)     | **Manuel** | Müşteri sayısı az, karmaşıklığa değmez |
| İleride yurtdışı şirket | **Stripe** | Endüstri standardı                     |

İlk implementasyon: **iyzico + Manuel**. Stripe ileride eklenir.

---

## Mimari

```
┌──────────────┐
│   Frontend   │──── "Abone Ol" ──►  POST /api/subscriptions/checkout
└──────────────┘                            │
                                            ▼
                                  ┌──────────────────┐
                                  │ IPaymentProvider  │ ←── Application interface
                                  │  .CreateCheckout  │
                                  └────────┬─────────┘
                                           │
                                   ┌───────▼────────┐
                                   │  IyzicoService  │ ←── Infrastructure impl
                                   └───────┬────────┘
                                           │
                                   ┌───────▼────────┐
                                   │    iyzico API   │ ←── Checkout page, ödeme, tahsilat
                                   └───────┬────────┘
                                           │ webhook
                                   ┌───────▼────────┐
                                   │ POST /webhooks  │ ←── Signature validate + DB mirror
                                   └───────┬────────┘
                                           │
                                   ┌───────▼────────┐
                                   │    Database     │ ←── Payment + Period kaydı
                                   └────────────────┘
```

Cancel/Upgrade/Downgrade aynı pattern:

- Frontend → provider API (iyzico panelinden de yapılabilir)
- Provider webhook → DB güncelleme
- Middleware → erişim durumu otomatik değişir

---

## IPaymentProvider Interface

```csharp
namespace KuyumSmart.Application.Common.Interfaces.Payment;

/// <summary>
/// Ödeme sağlayıcı abstraction. Provider abonelik lifecycle'ını yönetir.
/// Biz sadece checkout başlatır, webhook'ları dinleriz.
/// </summary>
public interface IPaymentProvider
{
    /// <summary>
    /// Provider'da checkout session oluşturur, ödeme URL'i döner.
    /// Kullanıcı bu URL'e yönlendirilir ve ödemeyi provider sayfasında yapar.
    /// </summary>
    Task<Result<string>> CreateCheckoutAsync(
        CheckoutRequest request, CancellationToken ct = default);

    /// <summary>
    /// Webhook payload'ını doğrular ve parse eder.
    /// Provider kendi signature header'ını headers'dan seçer.
    /// iyzico → "X-Iyzico-Signature", Stripe → "Stripe-Signature"
    /// Consumer (endpoint) kod değişmez — LSP.
    /// </summary>
    Result<ProviderEvent> ValidateWebhook(string payload, IReadOnlyDictionary<string, string> headers);
}
```

### CheckoutRequest

```csharp
public sealed record CheckoutRequest(
    int TenantId,
    string CustomerEmail,
    string CustomerName,
    SubscriptionPlan Plan,
    BillingCycle BillingCycle
);
```

### ProviderEvent

```csharp
/// <summary>
/// Provider'dan gelen webhook event'ini normalize eder.
/// Provider'a özel detaylar burada tek bir modele dönüştürülür.
/// </summary>
public sealed record ProviderEvent(
    ProviderEventType Type,
    string ProviderSubscriptionId,  // iyzico/Stripe sub ID
    string? ProviderTransactionId,  // İşlem referans no (idempotency için — yasal fatura değil)
    int TenantId,                   // Metadata'dan
    decimal? AmountPaid,            // Kuruş/cent → TRY/USD
    DateOnly? PeriodStart,          // Provider'ın bildirdiği period
    DateOnly? PeriodEnd,
    string? NewPlanId               // Plan değişikliğinde
);

public enum ProviderEventType
{
    PaymentSucceeded,    // Ödeme başarılı → period oluştur
    PaymentFailed,       // Ödeme başarısız → log, retry provider yapar
    SubscriptionCanceled,// İptal → EndedAt set et
    PlanChanged,         // Upgrade/downgrade → Plan güncelle
}
```

**Neden bu kadar basit?** Çünkü karmaşıklık provider'da. Biz sadece sonucu alıyoruz.

---

## Entity Değişiklikleri

### Kaldırılanlar

| Alan/Konsept                             | Neden                                                  |
| ---------------------------------------- | ------------------------------------------------------ |
| `PeriodCount`                            | 1 ödeme = 1 period. Provider cycle'ı yönetiyor         |
| `IsSupplementary`                        | Hiç kullanılmadı. YAGNI                                |
| `NoPeriodToSupplement` error             | Yukarıyla birlikte gider                               |
| `CreatePeriodForPayment` gap/grace logic | Tarihler her zaman dışarıdan gelir (form veya webhook) |
| `PaymentMethod.CreditCard = 2`           | DB'de veri yok. Rename: `OnlinePayment = 2`            |

### Eklenenler

| Alan                                  | Neden                                                      |
| ------------------------------------- | ---------------------------------------------------------- |
| `Tenant.ProviderCustomerId`           | Provider müşteri ID (iyzico/Stripe)                        |
| `Tenant.BillingProvider` enum         | Manuel vs Online ayrımı                                    |
| `Subscription.ProviderSubscriptionId` | Provider abonelik bağlantısı                               |
| `Payment.ProviderTransactionId`       | Webhook idempotency — provider işlem ref no (UNIQUE index) |

### Enum'lar

```csharp
// Domain/Tenants/BillingProvider.cs
public enum BillingProvider
{
    Manual = 0,   // SuperAdmin nakit/havale kaydeder
    Online = 1,   // iyzico/Stripe — provider yönetiyor
}

// Domain/Payments/PaymentMethod.cs (güncelleme)
public enum PaymentMethod
{
    Manual = 0,
    BankTransfer = 1,
    OnlinePayment = 2,   // eski CreditCard, rename
}
```

---

## Commit Planı

### Phase 1: Domain Sadeleştirme (mevcut sistemi basitleştir)

#### Commit 1: Entity Temizliği

- [ ] `PaymentMethod.CreditCard` → `OnlinePayment` rename
- [ ] `BillingProvider` enum oluştur
- [ ] `Tenant.cs` — `ProviderCustomerId`, `BillingProvider` ekle
- [ ] `Subscription.cs` — `ProviderSubscriptionId` ekle, `CreatePeriodForPayment` basitleştir
- [ ] `Payment.cs` — `ProviderPaymentId` ekle
- [ ] `SubscriptionErrors.cs` — `NoPeriodToSupplement` kaldır

**Dosyalar:** 5 değişen, 1 yeni (BillingProvider.cs)

#### Commit 2: Application Layer Sadeleştirme

- [ ] `RecordPaymentCommand` — `PeriodCount`, `IsSupplementary` kaldır
- [ ] Validator basitleştir
- [ ] Handler: 1 ödeme = 1 period, idempotency (ProviderPaymentId)

```csharp
public sealed record RecordPaymentCommand(
    int TenantId,
    decimal Amount,
    DateOnly PeriodStart,              // Her zaman zorunlu
    DateOnly PeriodEnd,                // Her zaman zorunlu
    PaymentMethod PaymentMethod,
    string? TransactionReference = null,
    string? Notes = null,
    string? ProviderPaymentId = null
) : ICommand<int>;
```

- **SuperAdmin:** Formda tarih seçer (frontend default: bugün → +1 ay).
- **Webhook:** Provider'ın tarihlerini geçer.
- **Tek yol, branching yok.**

Handler mantığı:

```
1. ProviderPaymentId varsa → duplicate check (idempotency)
2. Aktif subscription bul
3. PeriodStart/End ile period oluştur (her zaman var, if/else yok)
4. Payment + Period kaydet
5. Cache invalidate
```

**Dosyalar:** 2 değişen (command + validator)

#### Commit 3: EF Core + Migration

- [ ] Tenant/Subscription/Payment configuration — yeni alanlar + UNIQUE indexler
- [ ] Migration oluştur

**Dosyalar:** 3 değişen, 1 migration

---

### Phase 2: Provider Altyapısı

#### Commit 4: IPaymentProvider + iyzico Options

- [ ] `IPaymentProvider` interface (yukarıdaki — 2 method)
- [ ] `CheckoutRequest`, `ProviderEvent`, `ProviderEventType` record'ları
- [ ] `IyzicoOptions` — API key, secret key, base URL, callback URL
- [ ] `IyzicoOptionsValidator` — startup validation

**Dosyalar:** 4 yeni

#### Commit 5: IyzicoService Implementation

- [ ] `IyzicoService : IPaymentProvider`
- [ ] `CreateCheckoutAsync` — iyzico API call, checkout form URL döner
- [ ] `ValidateWebhook` — hash doğrulama, `ProviderEvent`'e normalize
- [ ] DI registration (`Infrastructure/DependencyInjection.cs`)
- [ ] NuGet: iyzico SDK paketi

**Dosyalar:** 1 yeni, 2 değişen (DI + csproj)

---

### Phase 3: Webhook + Checkout Endpoint

#### Commit 6: Webhook Handler

- [ ] `Api/Endpoints/PaymentWebhooks.cs` — thin router

```csharp
public class PaymentWebhooks : EndpointGroupBase
{
    public override string GroupName => "webhooks";

    public override void Map(RouteGroupBuilder group)
    {
        group.MapPost(HandleWebhook, "payment")
            .AllowAnonymous();
    }

    static async Task<IResult> HandleWebhook(
        HttpContext context,
        IPaymentProvider provider,
        IMediator mediator)
    {
        // 1. Body oku
        context.Request.EnableBuffering();
        var body = await new StreamReader(context.Request.Body).ReadToEndAsync();
        var headers = context.Request.Headers
            .ToDictionary(h => h.Key, h => h.Value.ToString());

        // 2. Validate — provider kendi header'ını seçer (iyzico/Stripe farketmez)
        var eventResult = provider.ValidateWebhook(body, headers);
        if (eventResult.IsFailure)
            return Results.BadRequest();

        // 3. Route to handler
        var evt = eventResult.Value;
        await mediator.Send(new HandlePaymentWebhookCommand(evt));

        // Always 200 — webhook retry is provider's job
        return Results.Ok();
    }
}
```

- [ ] `Application/Subscriptions/Webhook/HandlePaymentWebhookCommand.cs`

```csharp
public sealed record HandlePaymentWebhookCommand(ProviderEvent Event) : ICommand;

public sealed class HandlePaymentWebhookCommandHandler(
    IApplicationDbContext dbContext,
    IMediator mediator,
    IPublisher publisher,
    IOptions<SubscriptionOptions> options,
    ILogger<HandlePaymentWebhookCommandHandler> logger
) : ICommandHandler<HandlePaymentWebhookCommand>
{
    public async Task<Result> Handle(HandlePaymentWebhookCommand request, CancellationToken ct)
    {
        var evt = request.Event;

        return evt.Type switch
        {
            ProviderEventType.PaymentSucceeded => await HandlePaymentSucceeded(evt, ct),
            ProviderEventType.PaymentFailed => HandlePaymentFailed(evt),
            ProviderEventType.SubscriptionCanceled => await HandleCanceled(evt, ct),
            ProviderEventType.PlanChanged => await HandlePlanChanged(evt, ct),
            _ => Result.Success(), // Unknown event → 200, ignore
        };
    }

    private async Task<Result> HandlePaymentSucceeded(ProviderEvent evt, CancellationToken ct)
    {
        // idempotency + create period via RecordPaymentCommand
        var command = new RecordPaymentCommand(
            TenantId: evt.TenantId,
            Amount: evt.AmountPaid ?? 0,
            PeriodStart: evt.PeriodStart!.Value,
            PeriodEnd: evt.PeriodEnd!.Value,
            PaymentMethod: PaymentMethod.OnlinePayment,
            ProviderPaymentId: evt.ProviderTransactionId
        );
        var result = await mediator.Send(command, ct);
        return result.IsSuccess ? Result.Success() : result.ToResult();
    }

    private Result HandlePaymentFailed(ProviderEvent evt)
    {
        // Log only. Provider handles retry.
        logger.LogWarning("Payment failed for Tenant {TenantId}, Provider Sub {SubId}",
            evt.TenantId, evt.ProviderSubscriptionId);
        return Result.Success();
    }

    private async Task<Result> HandleCanceled(ProviderEvent evt, CancellationToken ct)
    {
        var subscription = await dbContext.Subscriptions
            .Where(s => s.ProviderSubscriptionId == evt.ProviderSubscriptionId)
            .SingleOrDefaultAsync(ct);

        if (subscription is null || subscription.EndedAt is not null)
            return Result.Success(); // Idempotent

        subscription.CancelAtPeriodEnd = true;
        await dbContext.SaveChangesAsync(ct);
        await publisher.Publish(new SubscriptionStatusChangedEvent(evt.TenantId), ct);
        return Result.Success();
    }

    private async Task<Result> HandlePlanChanged(ProviderEvent evt, CancellationToken ct)
    {
        if (evt.NewPlanId is null) return Result.Success();

        var subscription = await dbContext.Subscriptions
            .Where(s => s.ProviderSubscriptionId == evt.ProviderSubscriptionId)
            .SingleOrDefaultAsync(ct);

        if (subscription is null) return Result.Success();

        // Provider PriceId → SubscriptionPlan mapping
        // Bu mapping IyzicoOptions'tan gelir
        // Basit tutuyoruz: NewPlanId parse
        if (Enum.TryParse<SubscriptionPlan>(evt.NewPlanId, out var newPlan))
        {
            subscription.Plan = newPlan;
            await dbContext.SaveChangesAsync(ct);
            await publisher.Publish(new SubscriptionStatusChangedEvent(evt.TenantId), ct);
        }

        return Result.Success();
    }
}
```

- [ ] `SubscriptionStatusMiddleware` — webhook path'i whitelist'e ekle

**Dosyalar:** 2 yeni, 1 değişen

#### Commit 7: Checkout Endpoint

- [ ] `Application/Subscriptions/Checkout/CreateCheckoutCommand.cs`

```csharp
public sealed record CreateCheckoutCommand(
    SubscriptionPlan Plan,
    BillingCycle BillingCycle
) : ICommand<string>;  // Returns: checkout URL

public sealed class CreateCheckoutCommandHandler(
    IPaymentProvider paymentProvider,
    ICurrentUser currentUser,
    IApplicationDbContext dbContext
) : ICommandHandler<CreateCheckoutCommand, string>
{
    public async Task<Result<string>> Handle(CreateCheckoutCommand request, CancellationToken ct)
    {
        var tenantId = currentUser.TenantId
            ?? return Result.Failure<string>(Error.Unauthorized("Checkout.NoTenant", "Tenant required"));

        var tenant = await dbContext.Tenants.FindAsync([tenantId], ct);
        if (tenant is null)
            return Result.Failure<string>(Error.NotFound("Checkout.TenantNotFound", "Tenant not found"));

        var checkoutRequest = new CheckoutRequest(
            TenantId: tenantId,
            CustomerEmail: currentUser.Email ?? "",
            CustomerName: tenant.Name,
            Plan: request.Plan,
            BillingCycle: request.BillingCycle
        );

        return await paymentProvider.CreateCheckoutAsync(checkoutRequest, ct);
    }
}
```

- [ ] `Api/Endpoints/Subscriptions.cs`'e checkout endpoint ekle

```csharp
group.MapPost(CreateCheckout, "checkout")
    .RequireAuthorization();
```

**Dosyalar:** 1 yeni, 1 değişen

---

### Phase 4: Frontend

#### Commit 8: Frontend Değişiklikleri

- [ ] Subscription sayfasına "Online Ödeme" butonu ekle (BillingProvider=Online ise)
- [ ] Checkout sonrası query param ile bildirim göster (`?checkout=success`)
- [ ] `CreditCard` label → `Online Ödeme` label güncelle
- [ ] NSwag regeneration
- [ ] PeriodCount/IsSupplementary alanlarını formlardan kaldır

**Dosyalar:** ~4 frontend dosyası değişir

---

## Dosya Özeti

| Phase                  | Yeni  | Değişen | Toplam  |
| ---------------------- | ----- | ------- | ------- |
| 1: Domain Sadeleştirme | 1     | 10      | 11      |
| 2: Provider Altyapısı  | 5     | 2       | 7       |
| 3: Webhook + Checkout  | 3     | 2       | 5       |
| 4: Frontend            | 0     | ~4      | ~4      |
| **Toplam**             | **9** | **~18** | **~27** |

---

## CancelSubscription ve UpdateSubscription

**Bunları biz yazmıyoruz.** Provider hallediyor. Akış:

### Cancel

1. Kullanıcı iyzico müşteri panelinden iptal eder **VEYA** biz iyzico API çağırırız
2. iyzico webhook gönderir: `SubscriptionCanceled`
3. Webhook handler: `CancelAtPeriodEnd = true` set eder
4. Middleware: mevcut period bitince erişim kesilir

### Upgrade/Downgrade

1. Yeni checkout session açılır (farklı plan ile)
2. iyzico eski aboneliği iptal eder, yeniyi başlatır (veya prorate eder)
3. Webhook: `PlanChanged` event gelir
4. Handler: `subscription.Plan = newPlan` set eder

### Mevcut CancelSubscriptionCommand ne olacak?

**Kalıyor ama sadeleşiyor.** Manuel ödeme yapan tenant'lar için SuperAdmin hala cancel edebilmeli:

```csharp
// Mevcut: CancelSubscriptionCommand(TenantId, Reason)
// Bu aynen kalıyor — sadece Manuel tenant'lar için kullanılır.
// Online tenant'lar: provider webhook ile cancel olur.
```

### Mevcut UpdateSubscriptionCommand ne olacak?

**Kalıyor ama sadeleşiyor.** Manuel tenant'lar için plan değişikliği:

```csharp
// Mevcut: UpdateSubscriptionCommand(TenantId, NewPlan, NewBillingCycle)
// Bu aynen kalıyor — sadece Manuel tenant'lar için.
// Online tenant'lar: Yeni checkout veya provider panelinden değiştirir.
```

---

## Güvenlik

1. **Webhook signature validation** — her provider kendi hash/HMAC yöntemiyle (IPaymentProvider.ValidateWebhook)
2. **Webhook endpoint AllowAnonymous** — sadece signature ile güvenlik sağlanır
3. **TenantId spoofing koruması** — checkout metadata'sından TenantId gelir, DB ile cross-check
4. **UNIQUE index** — `ProviderPaymentId` ile duplicate ödeme kaydı önlenir
5. **URL'ler server-side** — callback/success URL'leri backend config'ten oluşturulur, frontend'den alınmaz
6. **Secrets** — API key/secret user-secrets veya Azure Key Vault'ta, asla appsettings'te değil

---

## Eski Plan ile Karşılaştırma

| Konu                      | Eski Plan (v2)                                       | Yeni Plan                                  |
| ------------------------- | ---------------------------------------------------- | ------------------------------------------ |
| Interface method sayısı   | 5 (Create, Cancel, Update, Validate, CreateCustomer) | **2** (CreateCheckout, ValidateWebhook)    |
| Webhook handler dosyaları | 5 ayrı MediatR command                               | **1** tek command + switch                 |
| Period hesaplama          | Dual overload, gap logic                             | **Her zaman tarih zorunlu, branching yok** |
| Cancel implementasyonu    | Biz Stripe API çağırıyorduk                          | **Provider hallediyor**                    |
| Upgrade implementasyonu   | Biz Stripe API çağırıyorduk                          | **Provider hallediyor** veya yeni checkout |
| StripeOptionsValidator    | Tüm plan/cycle combo check                           | **Basit key validation**                   |
| Toplam yeni dosya         | ~12                                                  | **~9**                                     |
| Karmaşıklık               | Yüksek                                               | **Düşük**                                  |

---

## iyzico Sonra, Stripe Nasıl Eklenir?

1. `StripeService : IPaymentProvider` yaz (Infrastructure layer)
2. `StripeOptions` + validator ekle
3. DI'da config'e göre hangi provider'ı inject edeceğini belirle:

```csharp
// Tenant bazlı veya global olabilir:
services.AddScoped<IPaymentProvider>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var provider = config["PaymentProvider"]; // "iyzico" veya "stripe"
    return provider switch
    {
        "stripe" => sp.GetRequiredService<StripeService>(),
        _ => sp.GetRequiredService<IyzicoService>(),
    };
});
```

Webhook endpoint'i de aynı — provider'a göre farklı signature validation, ama `ProviderEvent`'e normalize edildikten sonra aynı handler çalışır.

**Yani Stripe geçişinde 2 yeni dosya + 1 config değişikliği yeterli.**
