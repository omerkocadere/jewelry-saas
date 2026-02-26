# Cookie Authentication Migration Plan (v2)

## Bearer Token → Cookie-Based Authentication

**Branch**: `develop` (PR #89)
**Date**: 26 Şubat 2026
**Reviewed By**: Opus (7.1/10), Sonnet (6/10), Codex (6.5/10), Gemini (6.5/10) + Final Synthesis
**Version**: v2 — All critical issues from v1 resolved

---

## Özet

Bearer token tabanlı auth'u **cookie tabanlı auth'a** dönüştürüyoruz. Microsoft'un `MapIdentityApi<TUser>()` zaten `useCookies=true` query parametresi ile **built-in cookie desteği** sunuyor. Custom login endpointi yazmaya **gerek yok**.

### Temel Prensip

> "We recommend using cookies in browser-based applications, because, by default, the browser automatically handles them without exposing them to JavaScript."
> — [Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-api-authorization)

### MapIdentityApi Login — Nasıl Çalışıyor? (Kaynak Kod)

```csharp
// IdentityApiEndpointRouteBuilderExtensions.cs (ASP.NET Core source)
routeGroup.MapPost("/login", async (...
    [FromBody] LoginRequest login,
    [FromQuery] bool? useCookies,
    [FromQuery] bool? useSessionCookies, ...) =>
{
    var useCookieScheme = (useCookies == true) || (useSessionCookies == true);
    var isPersistent = (useCookies == true) && (useSessionCookies != true);

    signInManager.AuthenticationScheme = useCookieScheme
        ? IdentityConstants.ApplicationScheme   // ← Cookie auth
        : IdentityConstants.BearerScheme;       // ← Bearer token

    var result = await signInManager.PasswordSignInAsync(...);

    // Cookie veya Bearer token otomatik olarak set edilir.
    return TypedResults.Empty;
});
```

| Query Param              | Auth Scheme         | Cookie Persistent | Açıklama                            |
| ------------------------ | ------------------- | ----------------- | ----------------------------------- |
| `useCookies=true`        | `ApplicationScheme` | ✅ Evet           | Browser kapansa bile kalır (14 gün) |
| `useSessionCookies=true` | `ApplicationScheme` | ❌ Hayır          | Browser kapanınca silinir           |
| Hiçbiri / `false`        | `BearerScheme`      | N/A               | Mevcut Bearer token davranışı       |

---

## Mevcut Durum (Bearer Token)

### Backend

- `AddIdentityApiEndpoints<ApplicationUser>()` → Bearer token varsayılı
- `TokenService.cs` → `BearerTokenProtector.Protect()` ile Data Protection token üretir
- `ImpersonateUserCommand.cs` → `TokenService` ile impersonated user token'ları üretir, response body'de gönderir
- `Users.cs` → `identityGroup.MapIdentityApi<ApplicationUser>()` → `/identity/login`, `/identity/refresh` vb.

### Frontend

- `auth.service.ts` → Access token memory'de (signal), refresh token localStorage'da
- `auth.interceptor.ts` → `Authorization: Bearer <token>` header ekler, 401'de refresh dener
- `impersonation.service.ts` → SuperAdmin token'larını sessionStorage'a yedekler, impersonated token'ları AuthService'e set eder
- `credentials.interceptor.ts` → `withCredentials: true` (var ama app.config'e bağlı DEĞİL!)

---

## Hedef Durum (Cookie)

### Backend

- `MapIdentityApi` → Frontend `?useCookies=true` ile çağırır, **custom login endpointi YOK**
- Cookie options → `ConfigureApplicationCookie()` ile HttpOnly, Secure, SameSite=Lax, 14 gün sliding
- **XSRF/Antiforgery YOK** → `SameSite=Lax` + JSON-only API = CSRF koruması yeterli
- Logout → Tek custom endpoint (MapIdentityApi logout sağlamıyor)
- Impersonation → `ImpersonatorUserId` claim pattern (ABP yaklaşımı, backup cookie YOK)
- Data Protection → Key persistence (yeniden deploy sonrası cookie'ler geçerli kalsın)

### Frontend

- `credentialsInterceptor` → Aktif (tüm request'lere `withCredentials: true`)
- `authInterceptor` → Sadeleştirilmiş (sadece 401 → logout, init sırasında skip)
- `auth.service.ts` → Token management tamamen kaldırılır, `isInitializing` flag eklenir
- `impersonation.service.ts` → Token yönetimi kaldırılır, switchMap chain, nested subscribe düzeltilir

---

## Güvenlik Mimarisi — Neden XSRF/Antiforgery Kullanmıyoruz?

### Teknik Gerekçe (4/4 Agent Konsensüsü)

**`UseAntiforgery()` Minimal API'larda JSON endpoint'leri korumaz:**

1. ASP.NET Core'da antiforgery middleware **sadece `[FromForm]` kabul eden** endpoint'leri doğrular
2. KuyumSmart **%100 `[FromBody]` JSON** kullanıyor → antiforgery middleware **hiçbir şey yapmaz**
3. `SameSite=Lax` cookie attribute'ü zaten cross-site POST submission'ları **engeller** (asıl CSRF saldırı vektörü)
4. Angular'ın `withXsrfConfiguration()` cross-origin (farklı port) request'lerde XSRF header **göndermez**

**CSRF Koruması Katmanları:**

| Katman                                       | Koruma                                      | KuyumSmart'ta Durum |
| -------------------------------------------- | ------------------------------------------- | ------------------- |
| `SameSite=Lax`                               | Cross-site POST engeller                    | ✅ Aktif            |
| `Content-Type: application/json`             | Simple request değil → preflight gerektirir | ✅ Otomatik         |
| CORS `AllowCredentials()` + explicit origins | Sadece izinli origin'ler                    | ✅ Aktif            |
| `HttpOnly` cookie                            | XSS ile cookie çalınamaz                    | ✅ Aktif            |

> **Microsoft Learn**: "For web APIs that are called by a browser, the most common defense is the cookie SameSite attribute."

### Gelecekte Eklenebilir (Opsiyonel Defense-in-Depth)

Origin/Referer validation middleware eklenebilir — mutating request'lerin `Origin` header'ının izinli domain'den geldiğini doğrular. MVP için gerekli değil.

---

## Adım Adım Uygulama Planı

### Adım 1: Backend — Application Cookie Konfigürasyonu

**Dosya**: `backend/Infrastructure/Identity/IdentityServiceExtensions.cs`

`AddIdentityApiEndpoints` zaten cookie auth scheme'ini (`IdentityConstants.ApplicationScheme`) register ediyor. Biz sadece cookie'nin davranışını ve SecurityStamp validasyonunu konfigüre edeceğiz.

```csharp
// AddIdentityApiEndpoints'den SONRA ekle
services.ConfigureApplicationCookie(options =>
{
    // Cookie adı - unique, tenant-specific değil (multi-tenant claim-based)
    options.Cookie.Name = ".KuyumSmart.Auth";

    // HttpOnly: JavaScript erişimini engeller (XSS koruması)
    options.Cookie.HttpOnly = true;

    // Secure: Development'ta HTTP de kabul et, Production'da sadece HTTPS
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;

    // SameSite=Lax: CSRF koruması — cross-site POST'ları engeller
    // Strict kullanmıyoruz çünkü external link'lerden gelince auth kaybedilir
    // Bu AYNI ZAMANDA bizim CSRF koruması stratejimiz (XSRF token kullanmıyoruz)
    options.Cookie.SameSite = SameSiteMode.Lax;

    // 14 gün expiration (mevcut refresh token süresiyle aynı)
    options.ExpireTimeSpan = TimeSpan.FromDays(14);

    // Sliding expiration: Her istek cookie süresini yeniler
    // Refresh token mekanizmasının yerini alır
    options.SlidingExpiration = true;

    // ╔══════════════════════════════════════════════════════════════════╗
    // ║ .NET 10+: OnRedirectToLogin / OnRedirectToAccessDenied         ║
    // ║ override'ları GEREKSIZ!                                        ║
    // ║                                                                ║
    // ║ API endpoint'leri (TypedResults, [FromBody], SignalR)           ║
    // ║ otomatik olarak 401/403 döndürür, redirect YAPMAZ.             ║
    // ║                                                                ║
    // ║ https://learn.microsoft.com/aspnet/core/breaking-changes/      ║
    // ║ 10/cookie-authentication-api-endpoints                         ║
    // ╚══════════════════════════════════════════════════════════════════╝
});

// SecurityStamp validasyon aralığı — 5 dakikada bir kontrol
// Password değişikliği, role değişikliği vb. sonrası oturumu hızlıca invalidate eder
// Default 30 dakika — SaaS için çok uzun
services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.FromMinutes(5);
});
```

**Neden sliding expiration?**

- Mevcut sistemde refresh token 14 gün geçerliydi
- Sliding expiration aynı davranışı sağlar: aktif kullanıcı hiç logout olmaz
- Her API isteği cookie süresini otomatik yeniler
- Explicit refresh endpoint'ine gerek kalmaz

**Development ortamı notu**: Development'ta HTTPS olmadan çalışıyorsak `SecurePolicy` ayarı sorun olabilir:

```csharp
// Eğer dev ortamda HTTP kullanılıyorsa:
options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest    // Dev: HTTP de OK
    : CookieSecurePolicy.Always;          // Prod: Sadece HTTPS
```

`IHostEnvironment`'i `AddIdentityServices(this IServiceCollection services, IHostEnvironment environment)` parametresi olarak geçmek gerekir.

---

### Adım 2: Backend — Data Protection Key Persistence ⏸ ERTELENDİ

**Dosyalar**: `backend/Infrastructure/DependencyInjection.cs` veya yeni `DataProtectionExtensions.cs`

**Neden kritik?** ASP.NET Core Identity cookie'leri Data Protection ile şifrelenir. Varsayılan olarak key'ler in-memory'de oluşturulur. Yeniden deploy veya sunucu restart → **TÜM cookie'ler geçersiz** → tüm kullanıcılar zorla logout olur.

```csharp
// DependencyInjection.cs veya yeni DataProtectionExtensions.cs
services.AddDataProtection()
    .SetApplicationName("KuyumSmart")           // Multi-instance deployment'ta key paylaşımı
    .PersistKeysToFileSystem(                    // Seçenek A: Dosya sistemi
        new DirectoryInfo("/keys"))              // Docker: volume mount ile kalıcı yapılmalı
    // .PersistKeysToDbColumn(...)               // Seçenek B: Veritabanı (production önerisi)
    // .ProtectKeysWithCertificate(...)          // Seçenek C: Azure Key Vault (cloud deployment)
    .SetDefaultKeyLifetime(TimeSpan.FromDays(90));
```

**Production önerileri**:

- **Docker/Linux**: `PersistKeysToFileSystem` + volume mount
- **Azure App Service**: `PersistKeysToAzureBlobStorage` + `ProtectKeysWithAzureKeyVault`
- **Minimum**: `PersistKeysToFileSystem` ile başla, production'a göre değiştir

---

### Adım 3: Backend — Logout Endpoint Ekleme

**Dosya**: `backend/Api/Endpoints/Users.cs`

`MapIdentityApi` login, register, refresh, forgot/reset password, manage/2fa, manage/info sağlıyor ama **logout sağlamıyor**. Microsoft docs'un önerdiği pattern:

```csharp
// Users.cs → Map() metodu içinde, RequireAuthorization grubunda
groupBuilder
    .MapPost(Logout, "logout")
    .WithSummary("Logout current user — clears auth cookie")
    .Produces(StatusCodes.Status200OK)
    .RequireAuthorization();
```

```csharp
// Users.cs → Handler
private static async Task<IResult> Logout(SignInManager<ApplicationUser> signInManager)
{
    await signInManager.SignOutAsync();
    return TypedResults.Ok();
}
```

**Bu adımda yapılmayacak**:

- ❌ Custom login endpoint oluşturma → MapIdentityApi zaten sağlıyor
- ❌ Custom register endpoint → Zaten custom `RegisterUser` var, olduğu gibi kalacak
- ❌ Custom refresh endpoint → Sliding expiration ile gereksiz hale geliyor
- ❌ `/identity/refresh` endpoint'ini kaldırma → MapIdentityApi otomatik register ediyor, zararsız

---

### Adım 4: Backend — Impersonation'ı Cookie + Claim Tabanlı Yapma

**Dosyalar**:

- `backend/Api/Endpoints/Admin/Impersonation.cs`
- `backend/Application/Admin/Impersonate/ImpersonateUserCommand.cs`
- `backend/Application/Admin/Impersonate/ImpersonationResponse.cs`

#### ImpersonatorUserId Claim Pattern (ABP Yaklaşımı)

Mevcut akış: TokenService ile bearer token üret → response body'de gönder → frontend token swap yapsın.

Yeni akış:

1. `ImpersonateUserCommand` → `ClaimsPrincipal` hazırlar (ImpersonatorUserId claim ile)
2. Endpoint handler → `HttpContext.SignInAsync()` ile cookie set eder
3. Exit → `impersonator_id` claim'den admin ID oku → `UserManager.FindByIdAsync()` → `SignInManager.SignInAsync(admin)`
4. **Backup cookie YOK** — sadece claim-based exit

**Neden backup cookie değil?**

- Cookie size riski (SuperAdmin ticket ~2-4KB + impersonated cookie ~2KB → >4KB limit)
- Serialization karmaşıklığı (`TicketSerializer` + `IDataProtector`)
- Race condition: network failure sonrası orphaned backup cookie
- Tab concurrency sorunları
- ABP.io tam olarak bu claim-based pattern'i kullanıyor

#### 4a: ImpersonateUserCommand Refaktör

```csharp
// Application/Admin/Impersonate/ImpersonateUserCommand.cs

// Command
public record ImpersonateUserCommand(int UserId) : ICommand<ImpersonationResult>;

// Result — ClaimsPrincipal + metadata
public record ImpersonationResult(
    ClaimsPrincipal ClaimsPrincipal,    // SignInAsync için (impersonator_id claim içerir)
    int ImpersonatedUserId,
    string ImpersonatedUserName,
    string ImpersonatedUserEmail,
    int TenantId,
    string TenantName
);

// Handler — ITokenService bağımlılığı KALDIRILDI
public class ImpersonateUserCommandHandler(
    UserManager<ApplicationUser> userManager,
    IUserClaimsPrincipalFactory<ApplicationUser> claimsPrincipalFactory,
    ICurrentUser currentUser
) : ICommandHandler<ImpersonateUserCommand, ImpersonationResult>
{
    public async Task<Result<ImpersonationResult>> Handle(
        ImpersonateUserCommand request,
        CancellationToken cancellationToken)
    {
        // 1. Validate SuperAdmin
        if (!currentUser.IsSuperAdmin)
            return Result.Failure<ImpersonationResult>(AdminErrors.Impersonation.Unauthorized);

        // 2. Find target user
        var targetUser = await userManager.FindByIdAsync(request.UserId.ToString());
        if (targetUser is null)
            return Result.Failure<ImpersonationResult>(AdminErrors.Impersonation.UserNotFound);

        // 3. Generate ClaimsPrincipal for target user
        var claimsPrincipal = await claimsPrincipalFactory.CreateAsync(targetUser);

        // 4. Add impersonator_id claim for audit trail + exit support
        var identity = claimsPrincipal.Identity as ClaimsIdentity;
        identity?.AddClaim(new Claim(
            ClaimsPrincipalExtensions.ImpersonatorIdClaimType,
            currentUser.Id.ToString()
        ));

        // 5. Return ClaimsPrincipal + metadata
        return new ImpersonationResult(
            claimsPrincipal,
            targetUser.Id,
            $"{targetUser.FirstName} {targetUser.LastName}",
            targetUser.Email!,
            targetUser.TenantId!.Value,
            targetUser.Tenant?.Name ?? string.Empty
        );
    }
}
```

#### 4b: Impersonation Endpoint Refaktör

```csharp
// Api/Endpoints/Admin/Impersonation.cs

public class Impersonation : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(ImpersonateUser, "{userId:int}")
            .WithSummary("Login as another user — sets impersonated cookie with impersonator_id claim")
            .Produces<ImpersonationMetadataResponse>(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound);

        groupBuilder
            .MapPost(ExitImpersonation, "exit")
            .WithSummary("Exit impersonation — restore SuperAdmin session via impersonator_id claim")
            .Produces(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .RequireAuthorization(); // Not SuperAdmin — user IS impersonated user now
    }

    private static async Task<IResult> ImpersonateUser(
        ISender sender,
        int userId,
        HttpContext httpContext)
    {
        var result = await sender.Send(new ImpersonateUserCommand(userId));
        return await result.MatchAsync(
            async response =>
            {
                // Cookie swap: sign in as impersonated user
                // IsPersistent=false → Session cookie (browser kapanınca impersonation biter)
                await httpContext.SignInAsync(
                    IdentityConstants.ApplicationScheme,
                    response.ClaimsPrincipal,
                    new AuthenticationProperties { IsPersistent = false }
                );

                return TypedResults.Ok(new ImpersonationMetadataResponse(
                    response.ImpersonatedUserId,
                    response.ImpersonatedUserName,
                    response.ImpersonatedUserEmail,
                    response.TenantId,
                    response.TenantName
                ));
            },
            error => Task.FromResult<IResult>(CustomResults.Problem(error))
        );
    }

    private static async Task<IResult> ExitImpersonation(
        HttpContext httpContext,
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager)
    {
        // 1. impersonator_id claim'den SuperAdmin ID'yi oku
        var impersonatorId = httpContext.User.GetImpersonatorId();
        if (!impersonatorId.HasValue)
        {
            return TypedResults.BadRequest("Not currently impersonating");
        }

        // 2. SuperAdmin'i veritabanından bul
        var admin = await userManager.FindByIdAsync(impersonatorId.Value.ToString());
        if (admin is null)
        {
            return TypedResults.NotFound();
        }

        // 3. SuperAdmin olarak sign in (yeni cookie set eder, tüm claim'ler UserClaimsPrincipalFactory tarafından üretilir)
        // isPersistent=true → SuperAdmin'in orijinal 14 günlük oturumu geri gelir
        await signInManager.SignInAsync(admin, isPersistent: true);

        return TypedResults.Ok();
    }
}

// Response DTO — sadece metadata, token YOK
public record ImpersonationMetadataResponse(
    int ImpersonatedUserId,
    string ImpersonatedUserName,
    string ImpersonatedUserEmail,
    int TenantId,
    string TenantName
);
```

**Impersonation cookie neden session cookie?**

- `IsPersistent = false` → Browser kapanınca impersonation sona erer
- Güvenlik: Yanlışlıkla impersonation'da kalma riski sıfıra iner
- SuperAdmin'in orijinal oturumu persistent (14 gün) olarak geri gelir (exit'te)

**Exit endpoint neden `SuperAdminPolicy` gerektirmiyor?**

- Impersonation sırasında kullanıcı artık impersonated user olarak gözükür (SuperAdmin role'ü yok)
- Authorization `impersonator_id` claim kontrolü ile yapılır (handler içinde)
- `RequireAuthorization()` sadece authenticated olmasını gerektirir

---

### Adım 5: Backend — TokenService Kaldırma

**Dosyalar**:

- `backend/Infrastructure/Authentication/TokenService.cs` → **SİL**
- `backend/Application/Common/Interfaces/Authentication/ITokenService.cs` → **SİL**
- `backend/Infrastructure/Authentication/AuthenticationServiceExtensions.cs` → `ITokenService` kaydını kaldır (varsa)

**Neden?**

- TokenService'in tek kullanıcısı `ImpersonateUserCommandHandler`'dı → Adım 4 ile bu bağımlılık kalktı
- `MapIdentityApi` zaten `/login` ve `/refresh` endpoint'lerini sağlıyor
- Bearer scheme **aktif kalıyor** (MapIdentityApi tarafından register ediliyor) → Postman, .http dosyaları, gelecekte mobile app hala Bearer kullanabilir

**Kaldırılmayacak**:

- ❌ Bearer scheme → `AddIdentityApiEndpoints` otomatik register ediyor
- ❌ `/identity/login` (Bearer mode) → useCookies param olmadan çağırılınca hala bearer token döner
- ❌ `/identity/refresh` → MapIdentityApi otomatik register ediyor

**Güncellenecek**:

- `IdentityServiceExtensions.cs` → Bearer token comment'lerini güncelle → Cookie auth referansı ekle

---

### Adım 6: Frontend — credentialsInterceptor Aktifleştirme

**Dosya**: `angular/src/app/app.config.ts`

```typescript
import { credentialsInterceptor } from './core/interceptors/credentials.interceptor';

provideHttpClient(
  withInterceptors([
    credentialsInterceptor,          // 1. withCredentials: true (cookie gönderimi)
    authInterceptor,                 // 2. 401 → logout (init sırasında skip)
    loadingInterceptor,              // 3. Loading spinner
    subscriptionStatusInterceptor,   // 4. Subscription kontrolü
    errorInterceptor,                // 5. Error handling
  ]),
  // withXsrfConfiguration YOK!
  // SameSite=Lax + JSON-only API = CSRF koruması için yeterli
  // UseAntiforgery() Minimal API'larda [FromBody] JSON endpoint'lerini doğrulamaz
),
```

**Neden credentialsInterceptor ilk sırada?**

- Tüm request'lere `withCredentials: true` eklemeli
- Diğer interceptor'lardan önce çalışmalı ki cookie'ler gönderilsin

**Neden `withXsrfConfiguration()` YOK?**

- `UseAntiforgery()` Minimal API'larda JSON endpoint'lerini doğrulamadığı için backend'de antiforgery YOK
- Angular'ın XSRF interceptor'ını aktifleştirmenin anlamı yok
- `SameSite=Lax` zaten CSRF koruması sağlıyor

---

### Adım 7: Frontend — AuthService Sadeleştirme (EN BÜYÜK DEĞİŞİKLİK)

**Dosya**: `angular/src/app/core/auth/auth.service.ts`

#### Kaldırılacaklar (tamamı):

- `#accessToken` signal → Cookie'de, JavaScript erişimi yok
- `#tokenExpiry` signal → Sliding expiration, frontend takibi gereksiz
- `REFRESH_TOKEN_KEY`, `TOKEN_EXPIRY_KEY` → localStorage kullanımı bitti
- `isRefreshing`, `refreshTokenSubject` → Refresh mekanizması yok
- `handleAuthResponse()` → Token parse etme yok
- `setTokens()` → ImpersonationService tarafından kullanılıyordu, artık gereksiz
- `getAccessToken()` → Interceptor'da kullanılıyordu, artık gereksiz
- `isTokenExpired()` → Frontend token takibi yok
- `hasRefreshToken()` → Refresh mekanizması yok
- `storeRefreshToken()`, `getStoredRefreshToken()`, `clearTokens()` → localStorage yok
- `refreshToken()` → Sliding expiration ile gereksiz

#### Yeni AuthService:

```typescript
@Injectable({ providedIn: "root" })
export class AuthService {
  private readonly apiClient = inject(UsersClient);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);

  /**
   * APP_INITIALIZER sırasında 401 hatalarını interceptor'ın yakalamasını engeller.
   * true iken interceptor 401'leri ignore eder (logout tetiklemez).
   */
  #initializing = false;
  get isInitializing(): boolean {
    return this.#initializing;
  }

  /**
   * App başlangıcında session restore.
   * Cookie geçerli ise profile endpoint çalışır, değilse sessiz kalır.
   * Guard'lar zaten protected route'larda login'e yönlendirecek.
   */
  async initialize(): Promise<void> {
    this.#initializing = true;
    try {
      await firstValueFrom(this.fetchCurrentUserProfile());
    } catch {
      // Cookie yok veya expired — silent fail
      // Interceptor bu 401'i yakalayıp logout tetiklemeyecek (#initializing = true)
    } finally {
      this.#initializing = false;
    }
  }

  /**
   * Login — MapIdentityApi'nin /login endpoint'ini useCookies=true ile çağır.
   * Response body BOŞ gelir (cookie Set-Cookie header'da).
   * Sonra profile fetch ederiz.
   */
  login(email: string, password: string): Observable<UserProfileDto> {
    return this.apiClient.login({ email, password }, true).pipe(
      // useCookies=true
      switchMap(() => this.fetchCurrentUserProfile()),
    );
  }

  /**
   * Logout — Önce local state temizle (responsive UX), sonra backend'e fire-and-forget.
   * Backend cookie'yi sunucu tarafında da temizler.
   * Backend'e ulaşılamasa bile cookie sliding expiration ile kendiliğinden expire olur.
   */
  logout(): void {
    // 1. Önce local state temizle — user hemen login sayfasını görsün
    this.sessionStore.clearSession();
    this.router.navigate(["/login"]);

    // 2. Fire-and-forget: Backend'den cookie'yi de temizle
    this.apiClient.logout().subscribe();
  }

  /**
   * Profile fetch — cookie geçerli ise çalışır.
   * Hem login sonrası hem de impersonation sonrası kullanılır.
   */
  fetchCurrentUserProfile(): Observable<UserProfileDto> {
    return this.apiClient.getProfile().pipe(
      tap((profile) => {
        this.sessionStore.setUser(profile);
        this.sessionStore.setRoles(profile.roles);
      }),
    );
  }
}
```

**Dikkat**: `login()` metodunun NSwag client'ındaki imzası değişecek çünkü `useCookies` query param'ı var. NSwag regenerate sonrası `UsersClient.login()` metodu `useCookies?: boolean` parametresi alacak. Response type'ı da `void` olmalı — NSwag config'te kontrol edilecek.

---

### Adım 8: Frontend — authInterceptor Sadeleştirme

**Dosya**: `angular/src/app/core/auth/auth.interceptor.ts`

#### Kaldırılacaklar:

- `addTokenToRequest()` → Authorization header ekleme yok
- `handle401Error()` → Refresh mekanizması yok
- `SKIP_AUTH_ENDPOINTS` → Tüm endpoint'lere cookie gidiyor, skip gereksiz

#### Yeni authInterceptor:

```typescript
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);

  // Sadece API request'lerini yakala
  if (!isApiRequest(req.url)) {
    return next(req);
  }

  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401) {
        // APP_INITIALIZER sırasında 401'leri ignore et — session restore başarısız oldu
        // Guard'lar zaten login'e yönlendirecek, interceptor burada logout tetiklemeli değil
        if (authService.isInitializing) {
          throw error; // Interceptor'dan geç, initialize()'daki catch yakalar
        }

        // Logout endpoint'ine giden 401'lerde sonsuz döngü riski var:
        // logout() → POST /logout → 401 → interceptor → logout() → ...
        // Bu yüzden logout URL'si için skip ediyoruz
        try {
          const path = new URL(req.url, location.origin).pathname;
          if (path.endsWith("/logout")) {
            throw error;
          }
        } catch {
          // URL parse hatası — güvenli tarafta kal, throw et
          throw error;
        }

        // Cookie expired veya SecurityStamp değişti → logout
        authService.logout();
        return EMPTY;
      }
      throw error;
    }),
  );
};

/**
 * Check if the URL is an API request (matches environment.apiUrl)
 */
function isApiRequest(url: string): boolean {
  const matchesApiUrl = url.startsWith(environment.apiUrl);
  const matchesLocalUrl =
    !environment.production && environment.localUrl ? url.startsWith(environment.localUrl) : false;
  return matchesApiUrl || matchesLocalUrl;
}
```

**Neden bu kadar basit?**

- Cookie browser tarafından otomatik gönderilir → Header eklemeye gerek yok
- Sliding expiration → Refresh mekanizmasına gerek yok
- 401 = cookie expired veya SecurityStamp değişti → Tek yapılacak şey logout
- İki edge case koruması: `isInitializing` + logout URL skip

---

### Adım 9: Frontend — ImpersonationService Refaktör

**Dosya**: `angular/src/app/core/auth/impersonation.service.ts`

#### Kaldırılacaklar:

- `ImpersonationSession` interface → Token alanları gereksiz (sadece metadata kalır)
- `sessionStorage` token backup → Backend claim-based yönetiyor
- `authService.setTokens()` çağrıları → Method zaten kaldırılacak
- `getRefreshToken()` → localStorage kullanımı bitti
- Nested subscribe anti-pattern → `switchMap` chain ile düzeltilecek

#### Yeni ImpersonationService:

```typescript
/** Impersonation metadata — sadece UI bilgisi, token YOK */
export interface ImpersonationMetadata {
  userId: number;
  userName: string;
  tenantId: number;
  tenantName: string;
}

@Injectable({ providedIn: "root" })
export class ImpersonationService {
  private readonly apiClient = inject(ImpersonationClient);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);

  private readonly IMPERSONATION_KEY = "kuyumsmart_impersonation";

  /** Impersonation state — sessionStorage'dan restore edilir */
  readonly #isImpersonating = signal<boolean>(false);
  readonly isImpersonating = this.#isImpersonating.asReadonly();

  /** Impersonation metadata */
  readonly #impersonationInfo = signal<ImpersonationMetadata | null>(null);
  readonly impersonationInfo = this.#impersonationInfo.asReadonly();

  constructor() {
    // sessionStorage'dan impersonation state'ini restore et (sadece metadata)
    const stored = sessionStorage.getItem(this.IMPERSONATION_KEY);
    if (stored) {
      try {
        this.#isImpersonating.set(true);
        this.#impersonationInfo.set(JSON.parse(stored));
      } catch {
        sessionStorage.removeItem(this.IMPERSONATION_KEY);
      }
    }
  }

  /**
   * Impersonate — Backend cookie swap yapar, frontend sadece profile fetch eder.
   * switchMap chain ile nested subscribe anti-pattern düzeltildi.
   */
  impersonate(userId: number): Observable<void> {
    return this.apiClient.impersonateUser(userId).pipe(
      tap((response) => {
        // Sadece metadata sakla (token yok!)
        const metadata: ImpersonationMetadata = {
          userId: response.impersonatedUserId,
          userName: response.impersonatedUserName,
          tenantId: response.tenantId,
          tenantName: response.tenantName,
        };
        this.#isImpersonating.set(true);
        this.#impersonationInfo.set(metadata);
        sessionStorage.setItem(this.IMPERSONATION_KEY, JSON.stringify(metadata));
      }),
      // switchMap ile profile fetch — nested subscribe YOK
      switchMap(() => this.authService.fetchCurrentUserProfile()),
      tap(() => this.router.navigate(["/"])),
      catchError(() => {
        this.clearImpersonationState();
        this.router.navigate(["/login"]);
        return EMPTY;
      }),
    );
  }

  /**
   * Exit — Backend impersonator_id claim'den SuperAdmin'i bulur ve cookie restore eder.
   * switchMap chain ile nested subscribe anti-pattern düzeltildi.
   */
  exitImpersonation(): void {
    this.apiClient
      .exitImpersonation()
      .pipe(
        tap(() => this.clearImpersonationState()),
        switchMap(() => this.authService.fetchCurrentUserProfile()),
        tap(() => this.router.navigate(["/platform/tenants"])),
        catchError(() => {
          this.clearImpersonationState();
          this.authService.logout();
          return EMPTY;
        }),
      )
      .subscribe();
  }

  private clearImpersonationState(): void {
    this.#isImpersonating.set(false);
    this.#impersonationInfo.set(null);
    sessionStorage.removeItem(this.IMPERSONATION_KEY);
  }
}
```

---

### Adım 10: Backend — TokenService ve Bearer İlgili Kodu Temizleme

**Silinecek dosyalar**:

- `backend/Infrastructure/Authentication/TokenService.cs`
- `backend/Application/Common/Interfaces/Authentication/ITokenService.cs`

**Güncellenecek dosyalar**:

- `backend/Infrastructure/DependencyInjection.cs` veya `AuthenticationServiceExtensions.cs` → `ITokenService` kaydını kaldır
- `backend/Infrastructure/Identity/IdentityServiceExtensions.cs` → Bearer token comment'lerini güncelle, cookie referansı ekle
- `backend/Application/Admin/Impersonate/ImpersonateUserCommand.cs` → `ITokenService` bağımlılığını kaldır (Adım 4'te zaten yapıldı)
- `ImpersonationResponse.cs` → Token alanlarını kaldır veya `ImpersonationMetadataResponse` ile değiştir

**Bearer scheme kalıyor** (kaldırılmayacak):

- `AddIdentityApiEndpoints<ApplicationUser>()` hem Bearer hem Cookie scheme'ini register eder
- `/identity/login` (useCookies param olmadan) hala Bearer token döner
- Postman, .http dosyaları, API testing araçları Bearer kullanmaya devam edebilir
- Gelecekte mobile app eklenirse Bearer scheme hazır

---

### Adım 11: NSwag Client Regenerate + Build Doğrulama

#### Sıralama (KRİTİK):

```powershell
# 1. Backend değişikliklerini yap (Adım 1-5, 10)
# 2. Backend'i derle ve çalıştır
cd backend/Api
dotnet build
dotnet run  # Terminal 1'de çalışır bırak

# 3. NSwag client'ını regenerate et (AYRI terminal!)
cd angular
npm run nswag

# 4. Frontend değişikliklerini yap (Adım 6-9)
# 5. Frontend'i derle
npm run build
```

**NSwag sonrası kontrol edilecekler**:

- `UsersClient.login()` methodu `useCookies?: boolean` parametresi almalı
- `UsersClient.logout()` methodu eklenmeli
- `ImpersonationClient.impersonateUser()` → dönüş tipi `ImpersonationMetadataResponse` olmalı (token alanları yok)
- `ImpersonationClient.exitImpersonation()` methodu eklenmeli
- `AccessTokenResponse` artık login'de kullanılmayacak (import kaldırılabilir)

**NSwag response type sorunu**:
`POST /login?useCookies=true` boş response döner. NSwag `AccessTokenResponse` dönüş tipi generate edebilir. Bu durumda:

- `nswag.json`'da response type mapping kontrol et
- Gerekirse NSwag config'te `operationResponseProcessors` ayarla
- Veya Angular tarafında response'u ignore et (`switchMap(() => ...)`)

---

### Adım 12: Güvenlik Doğrulama ve Test

#### Backend Testleri:

1. **Login cookie testi**:

   ```http
   POST /api/users/identity/login?useCookies=true
   Content-Type: application/json
   { "email": "admin@test.com", "password": "Test123!" }
   # Response: 200 OK, body boş, Set-Cookie header var
   # Cookie: .KuyumSmart.Auth=<encrypted_value>; HttpOnly; Secure; SameSite=Lax; Path=/
   ```

2. **Cookie ile authenticated request**:

   ```http
   GET /api/users/profile
   Cookie: .KuyumSmart.Auth=<cookie_value>
   # Response: 200 OK, UserProfileDto
   ```

3. **.NET 10 401/403 davranışı** (redirect YOK):

   ```http
   GET /api/users/profile
   # (Cookie yok)
   # Response: 401 Unauthorized (redirect DEĞİL!)
   ```

4. **Logout testi**:

   ```http
   POST /api/users/logout
   Cookie: .KuyumSmart.Auth=<cookie_value>
   # Response: 200 OK, Set-Cookie: .KuyumSmart.Auth=; expires=Thu, 01 Jan 1970
   ```

5. **Impersonation testi**:

   ```http
   POST /api/admin/impersonation/5
   Cookie: .KuyumSmart.Auth=<superadmin_cookie>
   # Response: 200 OK + ImpersonationMetadataResponse (token yok!)
   # Set-Cookie: .KuyumSmart.Auth=<impersonated_cookie>; HttpOnly

   GET /api/users/profile
   Cookie: .KuyumSmart.Auth=<impersonated_cookie>
   # Response: 200 OK, impersonated user profile
   # Claims'de impersonator_id mevcut

   POST /api/admin/impersonation/exit
   Cookie: .KuyumSmart.Auth=<impersonated_cookie>
   # Response: 200 OK
   # Set-Cookie: .KuyumSmart.Auth=<superadmin_cookie>; HttpOnly
   ```

6. **Cookie boyutu kontrolü**:

   ```
   DevTools → Application → Cookies → .KuyumSmart.Auth
   # Boyut < 3.5 KB olmalı (4KB limit)
   ```

7. **SecurityStamp invalidation testi**:

   ```
   1. Login → cookie al
   2. Şifre değiştir (farklı client/endpoint)
   3. 5 dakika bekle (SecurityStampValidationInterval)
   4. Eski cookie ile request → 401 (SecurityStamp uyuşmuyor)
   ```

8. **Data Protection key persistence testi**:
   ```
   1. Login → cookie al
   2. Backend'i restart et (dotnet run → Ctrl+C → dotnet run)
   3. Aynı cookie ile request → 200 (key persist ediyor)
   ```

#### Frontend Testleri:

1. Login → Cookie set ediliyor mu? (DevTools → Application → Cookies)
2. Page refresh → Session korunuyor mu? (profile yükleniyor mu?)
3. 14 gün inaktivite → Cookie expire oluyor mu?
4. Impersonate → Cookie swap oluyor mu? Profile değişiyor mu?
5. Exit impersonation → SuperAdmin session geri geliyor mu?
6. Logout → Cookie temizleniyor mu? Login'e yönleniyor mu?
7. APP_INITIALIZER → Cookie expired iken app düzgün başlıyor mu? (login'e yönleniyor mu?)
8. Concurrent tabs → Bir tab'da logout → diğer tab'da 401 → login'e yönleniyor mu?

#### Güvenlik Kontrolü:

- [ ] Cookie HttpOnly=true (JavaScript ile DOM'dan erişilemez)
- [ ] Cookie Secure=true (sadece HTTPS) — dev'de SameAsRequest
- [ ] Cookie SameSite=Lax (cross-site POST CSRF koruması)
- [ ] **XSRF/Antiforgery YOK** — bilinçli karar, SameSite=Lax yeterli
- [ ] localStorage'da token bilgisi yok (temiz)
- [ ] sessionStorage'da sadece impersonation metadata (token yok)
- [ ] 401 response'ta cookie bilgisi sızdırılmıyor
- [ ] Data Protection key'ler persist ediliyor (restart sonrası cookie geçerli)
- [ ] SecurityStampValidationInterval = 5 dakika (session revocation responsive)
- [ ] Bearer scheme hala aktif (Postman/testing için çalışıyor)

---

## Etkilenen Dosyalar Özeti

### Backend (Değişecek)

| Dosya                                                     | İşlem                                    |
| --------------------------------------------------------- | ---------------------------------------- |
| `Infrastructure/Identity/IdentityServiceExtensions.cs`    | Cookie options + SecurityStampValidation |
| `Infrastructure/DependencyInjection.cs`                   | Data Protection key persistence          |
| `Api/Endpoints/Users.cs`                                  | Logout endpoint ekleme                   |
| `Api/Endpoints/Admin/Impersonation.cs`                    | Cookie swap + claim-based exit endpoint  |
| `Application/Admin/Impersonate/ImpersonateUserCommand.cs` | TokenService → ClaimsPrincipal           |
| `Application/Admin/Impersonate/ImpersonationResponse.cs`  | Token alanları → Metadata only           |

### Backend (Silinecek)

| Dosya                                                           | Neden                                                   |
| --------------------------------------------------------------- | ------------------------------------------------------- |
| `Infrastructure/Authentication/TokenService.cs`                 | Cookie auth'da gereksiz, tek kullanıcı impersonation'dı |
| `Application/Common/Interfaces/Authentication/ITokenService.cs` | Implementasyonu silindi                                 |

### Backend (DEĞİŞMEYECEK — Zaten Uygun)

| Dosya                                                              | Neden                                                     |
| ------------------------------------------------------------------ | --------------------------------------------------------- |
| `Api/Extensions/CorsExtensions.cs`                                 | `AllowCredentials()` + `ForwardedHeaders` zaten konfigüre |
| `Api/Extensions/SecurityExtensions.cs`                             | Antiforgery eklenmeyecek, mevcut hali yeterli             |
| `Infrastructure/Authentication/ClaimsPrincipalExtensions.cs`       | `ImpersonatorIdClaimType` zaten tanımlı                   |
| `Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs` | `TenantId` claim zaten ekleniyor                          |

### Frontend (Değişecek)

| Dosya                      | İşlem                                                                  |
| -------------------------- | ---------------------------------------------------------------------- |
| `app.config.ts`            | credentialsInterceptor ekleme (withXsrf YOK)                           |
| `auth.service.ts`          | ~280 satır → ~60 satır (token management kaldır, isInitializing ekle)  |
| `auth.interceptor.ts`      | ~154 satır → ~40 satır (refresh logic kaldır, init + logout skip ekle) |
| `impersonation.service.ts` | ~180 satır → ~80 satır (token backup kaldır, switchMap chain)          |

### Otomatik Güncellenen

| Dosya                    | İşlem            |
| ------------------------ | ---------------- |
| `core/api/api-client.ts` | NSwag regenerate |

---

## Risk Analizi

| Risk                                                                         | Etki                                         | Olasılık                       | Mitigation                                                                             |
| ---------------------------------------------------------------------------- | -------------------------------------------- | ------------------------------ | -------------------------------------------------------------------------------------- |
| Cookie boyutu >4KB                                                           | Claims sığmaz, cookie rejected               | Düşük                          | Claims minimal tut (UserId, TenantId, Roles, ImpersonatorId), test sırasında boyut ölç |
| Cookie SameSite localhost sorunu                                             | Dev ortamda cookie gitmez                    | Düşük                          | `SecurePolicy.SameAsRequest` kullan                                                    |
| NSwag type mismatch                                                          | Frontend derlenmez                           | Orta                           | Backend çalışırken regenerate, sonra frontend                                          |
| Data Protection key kaybı                                                    | Deploy sonrası tüm kullanıcılar logout       | Yüksek (eğer Adım 2 atlanırsa) | `PersistKeysToFileSystem` veya DB → Adım 2                                             |
| Impersonation exit sırasında DB lookup başarısız                             | SuperAdmin session kaybı                     | Çok düşük                      | Error handling → forced logout → tekrar login                                          |
| `.NET 10 redirect davranışı` değişikliği sonraki versiyonlarda geri alınırsa | 302 redirect olur                            | Çok düşük                      | Breaking change olarak document edildi, geri alınması beklenmez                        |
| Browser cookie kapasitesi                                                    | Farklı browser'larda cookie limit farklılığı | Çok düşük                      | Standard 4KB tüm modern browser'larda destekleniyor                                    |

### Rollback Stratejisi

Cookie auth'a geçiş **atomik değil** — hem backend hem frontend değişikliği gerektirir. Rollback:

1. **Git**: Tüm değişiklikler tek branch'de → `git revert` ile geri alınabilir
2. **Gradual**: Bearer scheme aktif kalıyor → mobile/testing client'lar etkilenmez
3. **Emergency**: Cookie config'i kaldır + frontend eski interceptor'ları geri al → Bearer'a dön
4. **Zero downtime**: MapIdentityApi hem Bearer hem Cookie destekliyor → geçiş sırasında her iki mod çalışır

---

## Migrasyon Sırası (Önemli!)

1. ✅ Backend cookie config (Adım 1)
2. ✅ Backend Data Protection (Adım 2)
3. ✅ Backend logout endpoint (Adım 3)
4. ✅ Backend impersonation refaktör (Adım 4)
5. ✅ Backend TokenService kaldır (Adım 5)
6. ✅ Backend cleanup (Adım 10)
7. ✅ Backend build doğrula (`dotnet build`)
8. ✅ Backend çalıştır (`dotnet run`)
9. ✅ NSwag regenerate (`npm run nswag`) — AYRI terminal!
10. ✅ Frontend interceptor config (Adım 6)
11. ✅ Frontend AuthService (Adım 7)
12. ✅ Frontend authInterceptor (Adım 8)
13. ✅ Frontend ImpersonationService (Adım 9)
14. ✅ Frontend build doğrula (`npm run build`)
15. ✅ Güvenlik test (Adım 12)

**KRİTİK**: Backend tamamen bitip çalışır halde olmalı, SONRA NSwag regenerate yapılmalı, SONRA frontend değişiklikleri yapılmalı. Aksi takdirde type mismatch'ler oluşur.

---

## v1 → v2 Değişiklik Özeti

| v1                               | v2                                 | Neden                                                     |
| -------------------------------- | ---------------------------------- | --------------------------------------------------------- |
| XSRF/Antiforgery var (Adım 2)    | **Tamamen kaldırıldı**             | UseAntiforgery() JSON API'larda hiçbir şey yapmaz         |
| `withXsrfConfiguration()` var    | **Kaldırıldı**                     | Backend'de antiforgery yok, frontend XSRF header gereksiz |
| `OnRedirectToLogin` override var | **Kaldırıldı**                     | .NET 10 otomatik 401/403 döndürür                         |
| Backup cookie impersonation      | **ImpersonatorUserId claim**       | Cookie size riski yok, basit, ABP pattern                 |
| Data Protection yok              | **Adım 2 olarak eklendi**          | Deploy sonrası cookie geçerliliği için zorunlu            |
| SecurityStampValidation yok      | **5 dakika olarak eklendi**        | SaaS için responsive session revocation                   |
| APP_INITIALIZER sorunsuz         | **isInitializing flag eklendi**    | 401 → logout yarış durumu önlendi                         |
| Nested subscribe var             | **switchMap chain ile düzeltildi** | Angular best practice, hata yönetimi iyileştirildi        |
| Logout backend-first             | **Local state first**              | Responsive UX, backend fire-and-forget                    |
| TokenService kararı belirsiz     | **SİL (YAGNI)**                    | Bearer scheme MapIdentityApi tarafından zaten sağlanıyor  |

---

**Last Updated**: 26 Şubat 2026 | **Target Framework**: .NET 10.0 | **Plan Version**: v2
