# KuyumSmart — Code Review & Improvement Plan

> **Tarih:** 22 Şubat 2026  
> **Gözden Geçirenler:** Copilot (ilk analiz) · GPT-5.3 Codex · Gemini 3 Pro  
> **Kapsam:** Backend (C# .NET 10 Minimal API, EF Core, MediatR) + Frontend (Angular 21, PrimeNG, NSwag)  
> **Toplam Bulgu:** 26 sorun — 4 öncelik katmanı

---

## Özet

| Öncelik                 | Sayı | Durum                             |
| ----------------------- | ---- | --------------------------------- |
| 🔴 P0 — Kritik Güvenlik | 6    | Prodüksiyona gitmeden önce düzelt |
| 🟠 P1 — Yüksek Öncelik  | 4    | Bu Sprint                         |
| 🟡 P2 — Orta Öncelik    | 8    | Sonraki Sprint                    |
| 🟢 P3 — İyileştirme     | 8    | Yol Haritası                      |

**Model Konsensüsü:** GPT-5.3 Codex 17/22 bulguyu onayladı + 4 ek öneri. Gemini 3 Pro tüm 22 bulguyu onayladı + S3 ACL bug'ını bağımsız olarak doğruladı.

---

## 🔴 P0 — KRİTİK GÜVENLİK (Prodüksiyona Gitmeden Önce Zorunlu)

### 1. CORS Her Ortamda Tüm Kaynaklara Açık

**Dosya:** `backend/Api/Extensions/CorsExtensions.cs`

**Sorun:** Tek bir `"DevelopmentPolicy"` tanımlı, `SetIsOriginAllowed(_ => true)` + `AllowCredentials()` kullanıyor. Bu politika dev ve prod'da aynı şekilde uygulanıyor — internet üzerindeki herhangi bir site kimlik doğrulamalı istekler gönderebilir.

**GPT Codex Eki:** Güvenilen proxy ve `ForwardedHeaders` konfigürasyonunu da doğru ayarla.

**Çözüm:**

```csharp
// appsettings.Production.json
{
  "AllowedOrigins": ["https://yourdomain.com", "https://app.yourdomain.com"]
}

// CorsExtensions.cs
options.AddPolicy("ProductionPolicy", policy =>
    policy.WithOrigins(configuration.GetSection("AllowedOrigins").Get<string[]>()!)
          .AllowAnyMethod()
          .AllowAnyHeader()
          .AllowCredentials()
          .WithExposedHeaders("X-Subscription-Status", "X-Access-Level", "X-Days-Remaining", "X-Is-Trial"));

// UseCorsPolicy - ortama göre uygula
app.UseCors(app.Environment.IsDevelopment() ? "DevelopmentPolicy" : "ProductionPolicy");
```

---

### 2. Refresh Token localStorage'da Tutuluyor (XSS Açığı)

**Dosya:** `angular/src/app/core/auth/auth.service.ts`

**Sorun:** `kuyumsmart_refresh_token` `localStorage`'a yazılıyor. Sayfadaki herhangi bir JavaScript buna erişebilir. XSS saldırısı = kalıcı oturum ele geçirme.

**Gemini Eki:** `credentialsInterceptor.ts`'nin `withCredentials: true` göndermesi, başlangıçta cookie tabanlı auth planlandığına işaret ediyor — yarım kalmış geçiş.

**Çözüm:**

- Backend `/login` ve `/refresh` endpoint'lerinde refresh token'ı `HttpOnly; Secure; SameSite=Strict` cookie olarak set et
- `auth.service.ts`'den `localStorage.setItem(this.REFRESH_TOKEN_KEY, ...)` kaldır
- Auth interceptor: 401 gelince sadece `/refresh` endpoint'ini çağır (tarayıcı cookie'yi otomatik gönderir), localStorage okumaya gerek yok

---

### 3. AllowedHosts: "\*" — Host Header Injection

**Dosya:** `backend/Api/appsettings.json`

**Sorun:** `"AllowedHosts": "*"` herhangi bir Host header değerine izin verir → host header injection / cache poisoning saldırılarına kapı açar.

**Çözüm:**

```json
// appsettings.Production.json
{
  "AllowedHosts": "yourdomain.com;api.yourdomain.com"
}
```

---

### 4. AWS Secret Alanları Config Yapısında

**Dosya:** `backend/Api/appsettings.json`, `backend/Infrastructure/DependencyInjection.cs`

**Sorun 1:** `"AccessKey": ""` ve `"SecretKey": ""` alanları appsettings.json'da tanımlı. Şu an boş, ama bu yapı geliştiricileri gerçek credential'ları oraya yazmaya teşvik eder (ve Git'e commit edilir).

**Sorun 2:** `AwsOptions` iki kez register ediliyor:

- Satır 75-78: `AddOptions<AwsOptions>().Bind(...).ValidateDataAnnotations().ValidateOnStart()` ✅
- Satır 86: `services.Configure<AwsOptions>(...)` ❌ (gereksiz tekrar)

**GPT Codex Eki:** AWS Secrets Manager veya Parameter Store kullan. Key'leri düzenli olarak döndür.

**Çözüm:**

```json
// appsettings.json'dan kaldır:
"AWS": {
  "Region": "eu-north-1",
  "S3": {
    "BucketName": "kuyumsmart-images"
    // AccessKey ve SecretKey OLMAYACAK
  }
}
```

- Dev: `dotnet user-secrets set "AWS:S3:AccessKey" "..."`
- Prod: EC2/ECS üzerinde IAM Role kullan (key'e hiç gerek yok)
- `DependencyInjection.cs` satır 86'yı sil

---

### 5. Auth Interceptor'da Modül Düzeyinde Değişken State

**Dosya:** `angular/src/app/core/auth/auth.interceptor.ts`

**Sorun:** `let isRefreshing = false` ve `const refreshTokenSubject = new BehaviorSubject<string | null>(null)` modül scope'unda tanımlı — class/service içinde değil. SSR'da, testlerde ve eş zamanlı request senaryolarında race condition yaratır.

**Çözüm:** Bu state'i `AuthService` içine taşı:

```typescript
// auth.service.ts
private isRefreshing = false;
private readonly refreshTokenSubject = new BehaviorSubject<string | null>(null);

// Interceptor bu service'i inject ederek state'e erişir
```

---

### 6. Rate Limiting Yok

**Dosya:** Her yerde — `AddRateLimiter` hiç konfigüre edilmemiş

**Sorun:** Login, kayıt ve image upload endpoint'lerinde rate limit yok. Brute force, credential stuffing ve DoS saldırılarına açık.

**GPT Codex Eki:** .NET'in built-in rate limiter'ını tenant/IP bazlı partition ile kullan.

**Çözüm:**

```csharp
// Program.cs veya extension metod
builder.Services.AddRateLimiter(options => {
    // Auth endpoint'leri: IP başına 5 istek/dakika
    options.AddFixedWindowLimiter("auth", o => {
        o.PermitLimit = 5;
        o.Window = TimeSpan.FromMinutes(1);
        o.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        o.QueueLimit = 0;
    });
    // Genel API: Tenant başına 300 istek/dakika
    options.AddSlidingWindowLimiter("api", o => {
        o.PermitLimit = 300;
        o.Window = TimeSpan.FromMinutes(1);
        o.SegmentsPerWindow = 6;
    });
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});
app.UseRateLimiter();

// Endpoint'lere ekle:
groupBuilder.MapPost(Login, "login").RequireRateLimiting("auth");
groupBuilder.MapPost(Register, "register").RequireRateLimiting("auth");
```

---

## 🟠 P1 — YÜKSEK ÖNCELİK (Bu Sprint)

### 7. Production'da Exception.Message Sızdırılıyor

**Dosya:** `backend/Api/Common/GlobalExceptionHandler.cs`

**Sorun:** `Detail = showStackTrace ? exception.ToString() : exception.Message` — production'da stack trace gösterilmiyor, ama `exception.Message` hâlâ dönüyor. EF Core hataları, SQL hataları gibi mesajlar iç yapıyı açığa çıkarabilir.

**Çözüm:**

```csharp
Detail = showStackTrace
    ? exception.ToString()
    : "An unexpected error occurred.",
Extensions = { ["traceId"] = httpContext.TraceIdentifier }
// Response header'a da ekle:
httpContext.Response.Headers["X-Trace-Id"] = httpContext.TraceIdentifier;
```

---

### 8. TenantValidationBehaviour Yanlış HTTP Status Döndürüyor

**Dosya:** `backend/Application/Common/Behaviours/TenantValidationBehaviour.cs`

**Sorun:** `UnauthorizedAccessException` fırlatıyor → HTTP 401 oluyor. Ama tenant context eksikliği bir yetkilendirme sorunudur → **HTTP 403 Forbidden** olmalı.

**Çözüm:**

```csharp
// Yeni exception tipi:
public class ForbiddenAccessException(string message) : Exception(message);

// GlobalExceptionHandler'a ekle:
ForbiddenAccessException => StatusCodes.Status403Forbidden,

// TenantValidationBehaviour'da:
throw new ForbiddenAccessException("Tenant context is required for this operation.");
```

---

### 9. ~~S3 ACL Eksik~~ — ✅ Geçersiz (Kapatıldı)

**Dosya:** `backend/Infrastructure/Services/S3ImageService.cs`

**Durum:** Bucket zaten public policy içerdiğinden `CannedACL` gereksizdir. Görseller `CannedACL` olmadan da erişilebilir durumda. Madde kapatıldı.

**Uzun vadeli (P3):** Private bucket + CloudFront OAC + pre-signed URL.

---

### 10. Health Check Endpoint Yok

**Sorun:** `/healthz` ve `/readyz` endpoint'leri yok. Docker, Kubernetes, load balancer ve deployment doğrulaması için gerekli.

**Çözüm:**

```csharp
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>("database")
    .AddCheck("s3", () => HealthCheckResult.Healthy()); // İleride gerçek S3 check ekle

app.MapHealthChecks("/healthz").AllowAnonymous();
app.MapHealthChecks("/readyz", new HealthCheckOptions {
    Predicate = r => r.Tags.Contains("ready")
}).AllowAnonymous();
```

---

## 🟡 P2 — ORTA ÖNCELİK (Sonraki Sprint)

### 11. Çift AwsOptions DI Kaydı

**Dosya:** `backend/Infrastructure/DependencyInjection.cs`  
**Çözüm:** Satır 86'yı (`services.Configure<AwsOptions>(...)`) sil. Satır 75-78'deki `AddOptions` versiyonu zaten validation içeriyor.

---

### 12. AddAuthorizationBuilder 3 Kez Çağrılıyor

**Dosya:** `backend/Api/Extensions/SecurityExtensions.cs`  
**Çözüm:**

```csharp
services.AddAuthorizationBuilder()
    .AddPolicy(SuperAdminPolicy, p => p.RequireRole(Roles.SuperAdmin))
    .AddPolicy(TenantAdminPolicy, p => p.RequireRole(Roles.TenantAdmin))
    .AddPolicy(TenantAdminOrSuperAdminPolicy, p => p.RequireRole(Roles.TenantAdmin, Roles.SuperAdmin));
```

---

### 13. Davranış Sınıflarında Tutarsız `sealed` Modifier

**Sorun:** `CachingBehaviour` `sealed`, diğerleri (`TenantValidationBehaviour`, `ValidationBehaviour`, `PerformanceBehaviour`, `LoggingBehaviour`) değil.  
**Çözüm:** Miras alınması amaçlanmayan tüm behavior ve interceptor sınıflarına `sealed` ekle. JIT devirtualization avantajı sağlar.

---

### 14. Subscription Interceptor'da Güvensiz Enum Cast

**Dosya:** `angular/src/app/core/interceptors/subscription-status.interceptor.ts`  
**Sorun:** `const status = statusHeader as SubscriptionStatus` — TypeScript'in `as` cast'i runtime'da doğrulama yapmaz. Geçersiz değer frontend state'ini sessizce bozar.

**Çözüm:**

```typescript
function parseEnum<T extends string>(value: string, enumValues: T[]): T | null {
  return enumValues.includes(value as T) ? (value as T) : null;
}

const status = parseEnum(statusHeader, Object.values(SubscriptionStatus));
if (!status) return; // Geçersiz değer — store'u güncelleme
```

---

### 15. isAuthEndpoint url.includes() Kullanıyor — Kırılgan Eşleşme

**Dosya:** `angular/src/app/core/auth/auth.interceptor.ts`  
**Sorun:** `url.includes('/register')` → `/api/products/register-items` gibi URL'ler yanlışlıkla eşleşir ve auth header eklenmez.

**GPT Codex Eki:** `SearchValues<string>` (.NET 9+) ile auth endpoint kontrolünü backend'de de iyileştir.

**Çözüm:**

```typescript
// Daha güvenli: URL path segment kontrolü
function isAuthEndpoint(url: string): boolean {
  try {
    const path = new URL(url).pathname;
    return SKIP_AUTH_ENDPOINTS.some((endpoint) => path.endsWith(endpoint));
  } catch {
    return false;
  }
}
```

---

### 16. UpdateProduct Command'ı Mutate Ediyor

**Dosya:** `backend/Api/Endpoints/Products.cs`  
**Sorun:** `command.Id = id` — record'u mutate ediyor. Record'lar immutable olmalı.

**Çözüm:**

```csharp
// Mevcut:
command.Id = id;

// Düzeltilmiş:
command = command with { Id = id };
```

---

### 17. credentialsInterceptor Yanıltıcı + Gereksiz

**Dosya:** `angular/src/app/core/interceptors/credentials.interceptor.ts`  
**Sorun:** Yorumlar "cookie tabanlı auth" diyor ama uygulama Bearer token kullanıyor. `withCredentials: true` tüm requestlere ekleniyor — gereksiz overhead ve CORS preflight maliyeti.

**Çözüm:** P0 item 2 (refresh token cookie'ye geçiş) yapılana kadar bu interceptor'ı kaldır. Geçiş yapıldıktan sonra sadece auth endpoint'lerine `withCredentials` ekle.

---

### 18. GetUsersByTenant'ta Pagination Yok

**Dosya:** `backend/Application/Users/GetByTenant/`  
**Sorun:** `List<UserProfileDto>` döndürüyor, sayfa limiti yok. Büyük tenant'larda full table scan.

**Çözüm:** `PageNumber` + `PageSize` query param'ları ekle, `PaginatedList<UserProfileDto>` döndür. Diğer endpoint'lerle tutarlı ol.

---

## 🟢 P3 — İYİLEŞTİRMELER (Yol Haritası)

### 19. Güvenlik Response Header'ları

```csharp
app.Use(async (ctx, next) => {
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});
```

### 20. HybridCache (.NET 9+) ile Yükselt

`MemoryCacheService` yerine `Microsoft.Extensions.Caching.Hybrid` kullan. L1 (in-memory) + L2 (Redis) birleşik cache + cache stampede koruması. `ICacheService` arayüzü kullanıldığı için consumer'larda değişiklik gerekmez.

### 21. CloudFront CDN + Private S3 Bucket

- S3 bucket'ı private yap
- CloudFront distribution + Origin Access Control (OAC) kur
- Public ürün görselleri için imzasız CloudFront URL
- Hassas görseller için pre-signed URL (15 dk TTL)
- DDoS koruması + global edge cache

### 22. Redis Distributed Cache

`IDistributedCache` yorumları "Redis-ready" diyor ama in-memory kullanılıyor. Horizontal scaling (birden fazla API instance) için Redis gerekli. `AddStackExchangeRedisCache()` ekle, production'da ortama göre seç.

### 23. Correlation ID'yi ProblemDetails'e Ekle

`GlobalExceptionHandler` `TraceIdentifier` loguyor ama response body'ye eklemiyor. Client-side destek referansı için hem response body'ye hem header'a ekle.

### 24. S3 Magic Byte Doğrulaması

Yorumlar "magic bytes check" diyor ama sadece ImageSharp'ın format doğrulamasına güveniliyor. Polyglot dosya saldırılarına karşı ImageSharp yüklemesinden önce explicit magic byte kontrolü ekle.

### 25. Angular linkedSignal Kullanımı

`SessionStore`'daki role-based computed state için Angular 21'in `linkedSignal`'ını kullan. İki yönlü sinyal bağımlılığı gerektiren türetilmiş state için uygundur.

### 26. OpenTelemetry Distributed Tracing

Redis, S3, EF Core sorguları ve dış API'lar büyüdükçe latency sorunlarını teşhis etmek için distributed tracing gerekli olacak. `OpenTelemetry.Extensions.Hosting` + `OpenTelemetry.Instrumentation.AspNetCore` + `OpenTelemetry.Instrumentation.EntityFrameworkCore` ekle.

---

## Öncelik Matrisi

| Öncelik                | Maddeler         | Efor        | Etki                  |
| ---------------------- | ---------------- | ----------- | --------------------- |
| 🔴 P0 — Şimdi Yap      | 1, 2, 3, 4, 5, 6 | Orta        | Kritik Güvenlik       |
| 🟠 P1 — Bu Sprint      | 7, 8, 9, 10      | Düşük-Orta  | Kararlılık / Doğruluk |
| 🟡 P2 — Sonraki Sprint | 11–18            | Düşük       | Kod Kalitesi          |
| 🟢 P3 — Yol Haritası   | 19–26            | Orta-Yüksek | Ölçek ve İyileştirme  |

---

## Model Konsensüs Özeti

| Model                    | Onaylanan                        | Ek Bulgular                                                                                                         |
| ------------------------ | -------------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| **Copilot (İlk Analiz)** | 22 bulgu                         | —                                                                                                                   |
| **GPT-5.3 Codex**        | 17/22 onayladı, 5'ini geliştirdi | JWT key rotation, SearchValues kullanımı, CSP nonce stratejisi, OpenTelemetry                                       |
| **Gemini 3 Pro**         | Tüm 22'yi onayladı               | S3 ACL bug'ını bağımsız doğruladı, cookie+bearer çakışmasını tespit etti, HybridCache + Angular linkedSignal önerdi |

**Üç kaynak oy birliğiyle hemfikir:** CORS sertleştirme → Refresh token HttpOnly cookie → Rate limiting, prodüksiyona geçmeden önce yapılması gereken ilk 3 değişikliktir.
