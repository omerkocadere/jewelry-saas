# ASP.NET Core Identity → Auth0 Migration Plan (Phase 1)

**Tarih**: 6 Mart 2026  
**Branch**: `develop`  
**Durum**: Planlandı — Uygulamaya Başlanmadı

---

## Özet

ASP.NET Core Identity tamamen kaldırılıyor. Kimlik doğrulama (authentication) Auth0'a taşınıyor. Kullanıcı profili, tenant ilişkisi ve rol bilgisi lokal veritabanında Auth0 `sub` claim'i ile bağlantılı basitleştirilmiş bir `User` tablosunda tutulmaya devam edecek.

**Impersonation Phase 2'ye ertelendi.** Mevcut impersonation implementasyonu ASP.NET Core Identity'nin `SignInAsync()` cookie mekanizmasına dayıyor. Auth0'da JWT Bearer token ile bu tamamen yeniden tasarlanması gerekiyor (Auth0 Organizations + token exchange). Phase 1'de sadece temel auth akışı kurulacak.

### Auth0 Konfigürasyonu

| Alan             | Değer                                   |
| ---------------- | --------------------------------------- |
| Domain           | `nc-ks.eu.auth0.com`                    |
| Client ID        | `PpohSHPEL68EdRmD6Nq63b2FI3EWxLsx`      |
| API Audience     | `https://kuyumsmart-api`                |
| Organizations    | Etkin (Phase 2 impersonation için)      |
| Application Type | SPA                                     |
| Dev URL          | `http://localhost:4201`                 |
| Prod URL         | `https://kuyumsmart.azurewebsites.net/` |

### Temel Mimari Kararlar

- **Hybrid yaklaşım**: Auth0 sadece kimlik doğrulama için. Kullanıcı profili, TenantId, rol bilgisi lokal `User` tablosunda. Auth0 `sub` claim → `Auth0SubjectId` kolonu üzerinden bağlantı.
- **Tek rol per kullanıcı**: Ayrı UserRole tablosu yerine `User.Role` string kolonu (mevcut kod bir kullanıcıya her seferinde tek rol atıyor).
- **Identity tabloları siliniyor**: Migration tüm `AspNet*` tablolarını kaldırır, `AspNetUsers` → `Users` olarak yeniden adlandırılır, şema basitleştirilir.
- **Cookie auth yok**: JWT Bearer token — XSRF/Antiforgery gereksiz.
- **Yeni kullanıcı akışı**: Auth0'da kayıt → JWT ile backend'e gelir → lokal profile yoksa setup wizard → Tenant + Store oluşturulur.

---

## Ön Koşul — Auth0 Dashboard Konfigürasyonu (Manuel)

Auth0 Application ayarlarına dev URL'leri ekle (mevcut prod URL'leri **koru**):

- **Allowed Callback URLs**: `http://localhost:4201` ekle
- **Allowed Logout URLs**: `http://localhost:4201` ekle
- **Allowed Web Origins**: `http://localhost:4201` ekle

---

## BACKEND DEĞİŞİKLİKLERİ

### Adım 1: Yeni `User` Domain Entity Oluştur

**Yeni dosya**: `backend/Domain/Users/User.cs`

`ApplicationUser` (IdentityUser) tamamen kaldırılıyor. Yerine bağımsız bir domain entity geliyor.

```csharp
public class User : FullAuditableEntity<int>, IUser, IMayBelongToTenant
{
    public required string Auth0SubjectId { get; set; }  // Auth0 sub claim: "auth0|abc123"
    public required string Email { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? PreferredLanguage { get; set; }        // BCP47: "tr-TR", "en-US"
    public int? TenantId { get; set; }                    // null → SuperAdmin
    public string Role { get; set; } = string.Empty;     // "SuperAdmin" | "TenantAdmin" | "TenantStaff"
    public virtual Tenant? Tenant { get; set; }
}
```

- `IdentityUser<int>` yok — tamamen bağımsız entity
- `FullAuditableEntity<int>` → Created, CreatedBy, LastModified, LastModifiedBy, IsDeleted, DeletedAt, DeletedBy
- Rol ayrı tablo yerine direkt kolonda: mevcut kod her kullanıcıya sadece bir rol atıyor

---

### Adım 2: `IUser` Domain Interface Güncelle

**Dosya**: `backend/Domain/Common/IUser.cs`

- `Auth0SubjectId` property ekle
- `Role` property ekle

---

### Adım 3: `ApplicationDbContext` — IdentityDbContext'ten Çıkar

**Dosya**: `backend/Infrastructure/Data/ApplicationDbContext.cs`

```csharp
// ÖNCE
public class ApplicationDbContext(...)
    : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>(options), IApplicationDbContext

// SONRA
public class ApplicationDbContext(...)
    : DbContext(options), IApplicationDbContext
```

- `DbSet<User> Users` ekle
- `IQueryable<IUser> IApplicationDbContext.Users` → `Set<User>()` kullan
- Identity using direktifleri kaldır
- `ConfigureGlobalQueryFilters` ve `ConfigureEntityIndexes` metodları **aynı** kalır
- `CurrentTenantId` property **aynı** kalır

---

### Adım 4: `UserConfiguration` — ApplicationUserConfiguration'ın Yerine

**Silinen dosya**: `backend/Infrastructure/Data/Configurations/ApplicationUserConfiguration.cs`  
**Yeni dosya**: `backend/Infrastructure/Data/Configurations/UserConfiguration.cs`

```csharp
public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");  // AspNetUsers → Users
        builder.Property(u => u.Auth0SubjectId).HasMaxLength(256).IsRequired();
        builder.HasIndex(u => u.Auth0SubjectId).IsUnique();
        builder.Property(u => u.Email).HasMaxLength(256).IsRequired();
        builder.Property(u => u.FirstName).HasMaxLength(100);
        builder.Property(u => u.LastName).HasMaxLength(100);
        builder.Property(u => u.Role).HasMaxLength(50).IsRequired();
        builder.Property(u => u.PreferredLanguage).HasMaxLength(10);
    }
}
```

---

### Adım 5: Auth0 JWT Bearer Konfigürasyonu

**Silinen dosya**: `backend/Infrastructure/Identity/IdentityServiceExtensions.cs`  
**Yeni method**: `AddAuth0Authentication()` — `backend/Infrastructure/DependencyInjection.cs` içinde ya da yeni extension dosyasında

```csharp
services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = $"https://{configuration["Auth0:Domain"]}/";
        options.Audience = configuration["Auth0:Audience"];
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            NameClaimType = ClaimTypes.NameIdentifier
        };
    });
```

**appsettings.json'a eklenecek**:

```json
"Auth0": {
  "Domain": "nc-ks.eu.auth0.com",
  "Audience": "https://kuyumsmart-api"
}
```

**NuGet**: `Microsoft.AspNetCore.Authentication.JwtBearer` → `Infrastructure.csproj`'a ekle

**Kaldırılanlar**: `AddIdentityApiEndpoints`, `ConfigureApplicationCookie`, `SecurityStampValidatorOptions`, `AddIdentityCore`, `AddRoles`, `AddEntityFrameworkStores`

---

### Adım 6: `Auth0ClaimsTransformation` — JWT'yi Lokal Veri ile Zenginleştir

**Yeni dosya**: `backend/Infrastructure/Authentication/Auth0ClaimsTransformation.cs`

```csharp
public class Auth0ClaimsTransformation(
    ApplicationDbContext dbContext,
    IMemoryCache cache
) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        var auth0Sub = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (auth0Sub is null) return principal;

        // Cache ile per-request DB lookup önleme (5 dk TTL)
        var user = await cache.GetOrCreateAsync($"user:{auth0Sub}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            return await dbContext.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Auth0SubjectId == auth0Sub);
        });

        if (user is null) return principal;  // Yeni kullanıcı — setup'a yönlendirilecek

        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim("user_id", user.Id.ToString()));
        if (user.TenantId.HasValue)
            identity.AddClaim(new Claim("tenant_id", user.TenantId.Value.ToString()));
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role));

        principal.AddIdentity(identity);
        return principal;
    }
}
```

**DI kaydı**: `services.AddScoped<IClaimsTransformation, Auth0ClaimsTransformation>()`

---

### Adım 7: `CurrentUser` — JWT'den Claims Oku

**Dosya**: `backend/Infrastructure/Authentication/CurrentUser.cs`

- Claim isimleri güncellenir: `user_id`, `tenant_id`, `ClaimTypes.Role`
- `ImpersonatorId` kaldırılır (Phase 2)
- `Auth0SubjectId` property eklenir (`ClaimTypes.NameIdentifier` okunur)

---

### Adım 8: `IUserManager` ve `UserManagerService` Yeniden Yaz

**Dosya**: `backend/Application/Common/Interfaces/Authentication/IUserManager.cs`

Kaldırılan methodlar (Identity bağımlı):

- `CreateUserAsync(password)` — kullanıcılar artık Auth0'da oluşturuluyor
- `AdminResetPasswordAsync` — Phase 2 (Auth0 Management API)
- `SignInAsImpersonatedUserAsync` — Phase 2
- `SignInWithIdAsync` — Phase 2

Eklenen methodlar:

- `FindByAuth0SubjectIdAsync(string auth0SubjectId) → Task<User?>`
- `ProvisionUserAsync(string auth0SubjectId, string email, string firstName, string lastName, int tenantId, string role) → Task<Result<int>>`

Kalan methodlar:

- `FindByEmailAsync`, `FindByIdAsync` — aynı
- `UpdateUserProfileAsync` — aynı (direkt DB)
- `UpdateUserRoleAsync` — basitleştirildi (UserRole tablosu yok)
- Tüm istatistik methodları — aynı (`CountUsersByTenantAsync`, vs.)

**Dosya**: `backend/Infrastructure/Authentication/UserManagerService.cs`

Tam yeniden yazım:

- `UserManager<ApplicationUser>`, `SignInManager`, `RoleManager` bağımlılıkları kalkar
- `ApplicationDbContext` direkt kullanılır
- Identity hata dönüştürme helper'ları kalkar

---

### Adım 9: Tenant Setup Endpoint — İlk Kez Giriş Yapan Kullanıcılar

**Yeni dosya**: `backend/Application/Users/Setup/SetupTenantCommand.cs`

```csharp
public sealed record SetupTenantCommand(
    string StoreName,
    string? TenantName = null
) : ICommand<UserProfileDto>;

// Handler akışı:
// 1. currentUser.Auth0SubjectId oku
// 2. Lokal User var mı? → Varsa hata (zaten setup yapılmış)
// 3. Transaction: Tenant → User (Auth0SubjectId ile, Role=TenantAdmin) → Store → Trial Subscription
// 4. UserProfileDto döndür
```

**Dosya**: `backend/Api/Endpoints/Users.cs`

| Değişiklik | Detay                                           |
| ---------- | ----------------------------------------------- |
| Eklendi    | `POST /api/users/setup` — RequireAuthorization  |
| Kaldırıldı | `POST /api/users/register` — Auth0 hallediyor   |
| Kaldırıldı | `POST /api/users/logout` — Auth0 hallediyor     |
| Kaldırıldı | Identity sub-group (`MapIdentityApi`)           |
| Kaldırıldı | `POST /api/users/{id}/reset-password` — Phase 2 |
| Korundu    | `GET /api/users/profile`                        |
| Korundu    | `PUT /api/users/profile`                        |
| Korundu    | User management endpoints (admin)               |

---

### Adım 10: `GetUserProfileQuery` — Yeni Kullanıcı Durumu

**Dosya**: `backend/Application/Users/GetProfile/GetUserProfileQuery.cs`

- Kullanıcı bulunamazsa (`currentUser.UserId` null) → özel hata döner (frontend setup'a yönlendirir)
- Roller `User.Role` property'den okunur (`userManager.GetRolesAsync()` yok)
- `IsImpersonating` kaldırılır (Phase 2)

---

### Adım 11: Middleware ve Pipeline Güncellemeleri

**Dosya**: `backend/Api/Program.cs`

- `MapIdentityApi` referansı kaldırılır
- Authentication middleware aynı kalır (artık JWT validate eder)
- Authorization middleware aynı kalır

**Dosya**: `backend/Api/Extensions/SecurityExtensions.cs`

- `SignInManager<ApplicationUser>` referansı kaldırılır (Logout artık yok)
- Authorization policy'leri aynı kalır (claim'deki `ClaimTypes.Role` kullanır)

**Dosya**: `backend/Api/Middleware/SubscriptionStatusMiddleware.cs`

- Whitelist güncellenir: `/api/users/identity/login` → `/api/users/setup`

---

### Adım 12: Identity Dosyalarını Sil

**Silinecek dosyalar:**

| Dosya                                                                        | Neden                                      |
| ---------------------------------------------------------------------------- | ------------------------------------------ |
| `backend/Infrastructure/Identity/ApplicationUser.cs`                         | ApplicationUser → User entity              |
| `backend/Infrastructure/Identity/IdentityServiceExtensions.cs`               | Auth0 JWT ile değiştirildi                 |
| `backend/Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs`   | Auth0ClaimsTransformation ile değiştirildi |
| `backend/Infrastructure/Identity/LocalizedIdentityErrorDescriber.cs`         | Identity yok                               |
| `backend/Infrastructure/Data/Configurations/ApplicationUserConfiguration.cs` | UserConfiguration ile değiştirildi         |
| `backend/Infrastructure/Data/Seeders/RoleSeeder.cs`                          | Roller artık User.Role kolonu              |
| `backend/Application/Users/Register/RegisterUserCommand.cs`                  | Auth0 hallediyor                           |
| `backend/Application/Users/Register/RegisterUserCommandValidator.cs`         | Aynı                                       |
| `backend/Application/Users/CookieLogin/` (varsa)                             | Cookie auth yok                            |

**Phase 2'ye ertelenenler (silinmiyor, devre dışı bırakılıyor):**

| Dosya                                          | Phase 2'deki Durum                        |
| ---------------------------------------------- | ----------------------------------------- |
| `backend/Application/Admin/Impersonate/`       | Auth0 Organizations ile yeniden yazılacak |
| `backend/Api/Endpoints/Admin/Impersonation.cs` | Auth0 ile yeniden yazılacak               |
| `backend/Application/Users/ResetPassword/`     | Auth0 Management API ile                  |
| `backend/Application/Users/Create/`            | Auth0 Management API ile                  |
| `backend/Domain/Users/ImpersonationErrors.cs`  | Phase 2'ye ertelendi                      |

---

### Adım 13: SuperAdmin Seeder Güncelle

**Dosya**: `backend/Infrastructure/Data/Seeders/SuperAdminSeeder.cs`

```csharp
// ÖNCE: UserManager.CreateAsync(password) ile Auth0'a bağımsız kullanıcı oluşturma
// SONRA: Sadece lokal User kaydı oluşturma (Auth0SubjectId config'den gelir)
```

- Auth0'da SuperAdmin kullanıcısı manuel oluşturulur (deployment adımı)
- `Auth0SubjectId` config'den okunur: `SuperAdmin:Auth0SubjectId`
- Seeder lokal `User` kaydını oluşturur: `{ Auth0SubjectId, Email, Role = "SuperAdmin", TenantId = null }`

**appsettings.json'a eklenecek**:

```json
"SuperAdmin": {
  "Auth0SubjectId": "auth0|XXXX",  // Auth0 dashboard'dan kopyalanır
  "Email": "admin@kuyumsmart.com"
}
```

---

### Adım 14: EF Core Migration

```powershell
cd backend/Api
dotnet ef migrations add Auth0Migration --project ../Infrastructure
dotnet ef database update --project ../Infrastructure
```

**Migration'ın yapacakları:**

| İşlem                  | Detay                                                                                                                                                                                                                       |
| ---------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Tablo yeniden adlandır | `AspNetUsers` → `Users`                                                                                                                                                                                                     |
| Kolon ekle             | `Auth0SubjectId` (nvarchar(256), NOT NULL, UNIQUE INDEX)                                                                                                                                                                    |
| Kolon ekle             | `Role` (nvarchar(50), NOT NULL)                                                                                                                                                                                             |
| Kolon sil              | `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, `NormalizedEmail`, `NormalizedUserName`, `UserName`, `AccessFailedCount`, `LockoutEnabled`, `LockoutEnd`, `TwoFactorEnabled`, `EmailConfirmed`, `PhoneNumberConfirmed` |
| Tablo sil              | `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims`                                                                                                            |

> ⚠️ **ÖNEMLİ**: Üretim ortamında mevcut `AspNetUsers` verilerinin `Auth0SubjectId` alanlarının doldurulması gerekir. Dev ortamında DB yeniden oluşturulabilir.

---

### Adım 15: NuGet Paket Değişiklikleri

**Eklenecek** (Infrastructure.csproj):

- `Microsoft.AspNetCore.Authentication.JwtBearer`

**Kaldırılacak**:

- `Microsoft.AspNetCore.Identity.EntityFrameworkCore`
- `Microsoft.AspNetCore.Identity.UI` (varsa)

---

## FRONTEND DEĞİŞİKLİKLERİ

### Adım 16: Auth0 Angular SDK Kur

```bash
cd angular
npm install @auth0/auth0-angular@2.x
```

---

### Adım 17: `app.config.ts` Güncelle

**Dosya**: `angular/src/app/app.config.ts`

```typescript
import { provideAuth0 } from '@auth0/auth0-angular';
import { authHttpInterceptorFn } from '@auth0/auth0-angular';

export const appConfig: ApplicationConfig = {
  providers: [
    provideRouter(routes, ...),
    provideAuth0({
      domain: environment.auth0.domain,
      clientId: environment.auth0.clientId,
      authorizationParams: {
        redirect_uri: window.location.origin,
        audience: environment.auth0.audience,
      },
      httpInterceptor: {
        allowedList: [`${environment.apiUrl}/*`],
      },
    }),
    provideHttpClient(
      withInterceptors([
        authHttpInterceptorFn,   // Auth0 JWT token attach eder
        languageInterceptor,
        loadingInterceptor,
        subscriptionStatusInterceptor,
        errorInterceptor,
        // KALDIRILDI: credentialsInterceptor (cookie yok)
        // KALDIRILDI: authInterceptor (Auth0 hallediyor)
      ])
      // KALDIRILDI: withNoXsrfProtection()
    ),
    // APP_INITIALIZER: AuthService.initialize() kaldırıldı
    // Auth0 kendi state'ini otomatik yönetiyor
    provideAppInitializer(() => inject(LanguageService).init()),
  ],
};
```

**`environment.ts`'e eklenecek**:

```typescript
export const environment = {
  apiUrl: "http://localhost:5122",
  auth0: {
    domain: "nc-ks.eu.auth0.com",
    clientId: "PpohSHPEL68EdRmD6Nq63b2FI3EWxLsx",
    audience: "https://kuyumsmart-api",
  },
};
```

---

### Adım 18: `AuthService` Yeniden Yaz

**Dosya**: `angular/src/app/core/auth/auth.service.ts`

```typescript
@Injectable({ providedIn: "root" })
export class AuthService {
  private readonly auth0 = inject(Auth0Service); // @auth0/auth0-angular
  private readonly usersClient = inject(UsersClient);
  private readonly sessionStore = inject(SessionStore);
  private readonly router = inject(Router);

  // Auth0 delegate
  readonly isAuthenticated$ = this.auth0.isAuthenticated$;
  readonly user$ = this.auth0.user$;
  readonly isLoading$ = this.auth0.isLoading$;

  // Lokal profil durumu
  readonly isNewUser = signal(false);

  login() {
    this.auth0.loginWithRedirect();
  }

  signup() {
    this.auth0.loginWithRedirect({
      authorizationParams: { screen_hint: "signup" },
    });
  }

  logout() {
    this.sessionStore.clearSession();
    this.auth0.logout({
      logoutParams: { returnTo: window.location.origin },
    });
  }

  fetchProfile(): Observable<UserProfileDto> {
    return this.usersClient.getProfile().pipe(
      tap((profile) => {
        this.sessionStore.setUser(profile);
        this.sessionStore.setRoles(profile.roles);
        this.isNewUser.set(false);
      }),
      catchError((err) => {
        if (err.status === 404) {
          // Yeni kullanıcı — setup wizard'a yönlendir
          this.isNewUser.set(true);
          this.router.navigate(["/setup"]);
        }
        return throwError(() => err);
      }),
    );
  }
}
```

**Kaldırılanlar (tamamı)**:

- Token yönetimi (`#accessToken`, `#tokenExpiry`, localStorage)
- Cookie logic (`initialize()` metodundaki profile restore)
- Cross-tab synchronization (`CrossTabAuthChannel`)
- Refresh mekanizması
- `isRefreshing`, `refreshTokenSubject`

---

### Adım 19: Guard'ları Güncelle

**Dosya**: `angular/src/app/core/auth/auth.guard.ts`

```typescript
export const authGuard: CanActivateFn = () => {
  const auth0 = inject(Auth0Service);
  const authService = inject(AuthService);
  const router = inject(Router);

  return auth0.isAuthenticated$.pipe(
    switchMap((isAuthenticated) => {
      if (!isAuthenticated) {
        auth0.loginWithRedirect({
          appState: { target: router.url },
        });
        return of(false);
      }
      // Lokal profil var mı?
      if (authService.isNewUser()) {
        return of(router.createUrlTree(["/setup"]));
      }
      return of(true);
    }),
  );
};
```

**Dosya**: `angular/src/app/core/auth/guest.guard.ts`

- `SessionStore.isAuthenticated()` yerine `Auth0Service.isAuthenticated$` kullan

**Dosyalar**: `admin.guard.ts`, `super-admin.guard.ts` — aynı kalır (`SessionStore` rolleri kontrol eder)

---

### Adım 20: Tenant Setup Sayfası Oluştur

**Yeni dosya**: `angular/src/app/features/auth/setup/setup.ts`  
**Yeni dosya**: `angular/src/app/features/auth/setup/setup.html`

```typescript
@Component({
  selector: "app-setup",
  standalone: true,
  templateUrl: "./setup.html",
  imports: [ReactiveFormsModule /* PrimeNG components */],
})
export class Setup {
  private readonly usersClient = inject(UsersClient);
  private readonly router = inject(Router);

  readonly form = new FormGroup({
    storeName: new FormControl("", [Validators.required, Validators.minLength(2), Validators.maxLength(200)]),
  });

  readonly isLoading = signal(false);

  submit() {
    if (this.form.invalid) return;
    this.isLoading.set(true);
    this.usersClient
      .setupTenant({ storeName: this.form.value.storeName! })
      .pipe(finalize(() => this.isLoading.set(false)))
      .subscribe({
        next: () => this.router.navigate(["/home"]),
        error: () => {
          /* hata mesajı */
        },
      });
  }
}
```

---

### Adım 21: Login/Register Sayfalarını Auth0'a Yönlendir

**Dosya**: `angular/src/app/features/auth/login/login.ts`

```typescript
// Mevcut form → Auth0 Universal Login'e redirect
export class Login {
  private readonly auth = inject(Auth0Service);

  ngOnInit() {
    this.auth.loginWithRedirect();
  }
}
```

**Dosya**: `angular/src/app/features/auth/register/register.ts`

```typescript
// Mevcut form → Auth0 Universal Login signup'a redirect
export class Register {
  private readonly auth = inject(Auth0Service);

  ngOnInit() {
    this.auth.loginWithRedirect({
      authorizationParams: { screen_hint: "signup" },
    });
  }
}
```

---

### Adım 22: Route'ları Güncelle

**Dosya**: `angular/src/app/app.routes.ts`

```typescript
export const routes: Routes = [
  // Auth0 callback — SDK otomatik halleder, route gerekli değil
  // (redirect_uri: window.location.origin → root'a döner)

  {
    path: 'login',
    component: Login,
    canActivate: [guestGuard],  // Zaten auth ise /home'a yönlendir
  },
  {
    path: 'register',
    component: Register,
    canActivate: [guestGuard],
  },
  {
    path: 'setup',
    loadComponent: () => import('./features/auth/setup/setup').then(m => m.Setup),
    // Auth0 ile authenticate olmuş ama lokal profil yok
  },
  {
    path: '',
    component: AppShell,
    canActivate: [authGuard],  // Auth0 kontrolü + lokal profil kontrolü
    children: [
      { path: 'home', loadComponent: ... },
      { path: 'profile', loadComponent: ... },
      { path: 'payment', loadComponent: ... },
      { path: 'products', loadChildren: ... },
      { path: 'platform', loadChildren: ..., canActivate: [superAdminGuard] },
      { path: 'admin', loadChildren: ..., canActivate: [adminGuard] },
    ],
  },
  { path: '**', redirectTo: 'home' },
];
```

**3 Durum Yönetimi**:

| Durum                                  | Sonuç                              |
| -------------------------------------- | ---------------------------------- |
| Auth0'da kimlik doğrulanmamış          | Auth0 Universal Login'e redirect   |
| Auth0'da doğrulanmış, lokal profil yok | `/setup` sayfası                   |
| Auth0'da doğrulanmış, lokal profil var | `/home` veya `/platform/dashboard` |

---

### Adım 23: `SessionStore` Güncelle

**Dosya**: `angular/src/app/core/state/session.store.ts`

- `isImpersonating` kaldırıldı — Phase 2'de Auth0 Organizations ile ekleneceek
- Geri kalan her şey aynı kalır (roles, permissions, user profile, clearSession vs.)

---

### Adım 24: Silinecek Frontend Dosyaları

| Dosya                                          | Neden                                          |
| ---------------------------------------------- | ---------------------------------------------- |
| `core/auth/cross-tab-auth.channel.ts`          | Auth0 SDK cross-tab state'i kendi hallediyor   |
| `core/interceptors/credentials.interceptor.ts` | Cookie auth yok, `withCredentials` gereksiz    |
| `core/auth/auth.interceptor.ts`                | Auth0 `authHttpInterceptorFn` ile değiştirildi |
| `core/auth/impersonation.service.ts`           | Phase 2'ye ertelendi                           |

---

### Adım 25: Error Interceptor Güncelle

**Dosya**: `angular/src/app/core/interceptors/error/api-error-handler-service.ts`

- 401 handler: `authService.logout()` yerine `auth0.loginWithRedirect()` çağır
- `/identity` endpoint path suppression kaldır (bu endpoint'ler yok artık)
- 404 handler (yeni): Profile endpoint'te 404 → `isNewUser = true` → `/setup`'a yönlendir

---

## BUILD VE DOĞRULAMA

### Adım 26: Backend Build Kontrolü

```powershell
cd backend/Api
dotnet build
```

Sıfır hata olmalı.

### Adım 27: NSwag Client Yeniden Oluştur

```powershell
# Terminal 1 — Backend çalışır bırak
cd backend/Api
dotnet run

# Terminal 2 — Ayrı terminal (dotnet run'u durdurmaz)
cd angular
npm run nswag
```

**NSwag sonrası kontrol edilecekler:**

- `UsersClient.setupTenant()` methodu eklenmeli
- `UsersClient.login()` ve `logout()` methodları kaldırılmış olmalı
- `UsersClient.register()` (identity) kaldırılmış olmalı
- `UserProfileDto` → `isImpersonating` property kaldırılmış olmalı

### Adım 28: Frontend Build Kontrolü

```powershell
cd angular
npm run build
```

TypeScript hataları sıfır olmalı.

---

## DOĞRULAMA TESTLERİ

### Fonksiyonel Testler

| Test                        | Beklenen Sonuç                                      |
| --------------------------- | --------------------------------------------------- |
| `http://localhost:4201` aç  | Auth0 Universal Login'e redirect                    |
| Auth0'da yeni hesap oluştur | Setup wizard'a yönlendirilme (`/setup`)             |
| Setup wizard form submit    | Tenant + Store oluşturulur, `/home`'a yönlendirilme |
| Mevcut kullanıcı ile giriş  | Direkt `/home` veya `/platform/dashboard`           |
| `GET /api/users/profile`    | Doğru kullanıcı verisi döner                        |
| Admin endpoint test         | Tenant isolation çalışıyor                          |
| SuperAdmin girişi           | `/platform/dashboard`'a yönlendirilme               |
| Logout                      | Auth0 logout, `http://localhost:4201`'e dönüş       |

### Güvenlik Kontroller

- [x] JWT token HTTP header'da (`Authorization: Bearer ...`) — cookie yok
- [x] CORS `AllowCredentials()` kaldırıldı (artık gerekli değil)
- [x] Tenant isolation çalışıyor (`tenant_id` claim'den)
- [x] Role-based policies çalışıyor (`ClaimTypes.Role` claim'den)
- [x] Yeni kullanıcı lokal profil olmadan veri erişemiyor
- [x] `Auth0SubjectId` unique index DB'de var

---

## ETKİLENEN DOSYALAR ÖZETİ

### Backend — Değiştirilecek

| Dosya                                                          | Değişiklik                                |
| -------------------------------------------------------------- | ----------------------------------------- |
| `Domain/Common/IUser.cs`                                       | `Auth0SubjectId`, `Role` ekle             |
| `Infrastructure/Data/ApplicationDbContext.cs`                  | `IdentityDbContext` → `DbContext`         |
| `Infrastructure/DependencyInjection.cs`                        | Identity DI → Auth0 JWT DI                |
| `Infrastructure/Authentication/CurrentUser.cs`                 | JWT claim okuma güncelle                  |
| `Infrastructure/Authentication/UserManagerService.cs`          | Identity bağımlılıkları kaldır            |
| `Infrastructure/Authentication/ClaimsPrincipalExtensions.cs`   | Claim tipi sabitleri güncelle             |
| `Application/Common/Interfaces/Authentication/IUserManager.cs` | Identity methodları kaldır                |
| `Application/Common/Interfaces/Authentication/ICurrentUser.cs` | `ImpersonatorId` kaldır                   |
| `Application/Users/GetProfile/GetUserProfileQuery.cs`          | Yeni kullanıcı durumu ekle                |
| `Api/Endpoints/Users.cs`                                       | Identity endpoint'leri kaldır, setup ekle |
| `Api/Program.cs`                                               | Pipeline güncelle                         |
| `Api/Middleware/SubscriptionStatusMiddleware.cs`               | Whitelist güncelle                        |
| `Api/Extensions/SecurityExtensions.cs`                         | `SignInManager` referansı kaldır          |
| `Infrastructure/Data/Seeders/SuperAdminSeeder.cs`              | Auth0SubjectId ile yeniden yaz            |

### Backend — Oluşturulacak

| Dosya                                                        | Açıklama               |
| ------------------------------------------------------------ | ---------------------- |
| `Domain/Users/User.cs`                                       | Yeni standalone entity |
| `Infrastructure/Data/Configurations/UserConfiguration.cs`    | EF Core config         |
| `Infrastructure/Authentication/Auth0ClaimsTransformation.cs` | JWT zenginleştirme     |
| `Application/Users/Setup/SetupTenantCommand.cs`              | Yeni kullanıcı setup   |
| `Application/Users/Setup/SetupTenantCommandValidator.cs`     | Validation             |

### Backend — Silinecek

| Dosya                                                                |
| -------------------------------------------------------------------- |
| `Infrastructure/Identity/ApplicationUser.cs`                         |
| `Infrastructure/Identity/IdentityServiceExtensions.cs`               |
| `Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs`   |
| `Infrastructure/Identity/LocalizedIdentityErrorDescriber.cs`         |
| `Infrastructure/Data/Configurations/ApplicationUserConfiguration.cs` |
| `Infrastructure/Data/Seeders/RoleSeeder.cs`                          |
| `Application/Users/Register/RegisterUserCommand.cs`                  |
| `Application/Users/Register/RegisterUserCommandValidator.cs`         |
| `Application/Users/CookieLogin/` (klasör)                            |

### Frontend — Değiştirilecek

| Dosya                                                  | Değişiklik                                      |
| ------------------------------------------------------ | ----------------------------------------------- |
| `app.config.ts`                                        | Auth0 provider + interceptor chain              |
| `app.routes.ts`                                        | `/setup` ekle, `/login`/`/register` basitleştir |
| `core/auth/auth.service.ts`                            | Tam yeniden yazım                               |
| `core/auth/auth.guard.ts`                              | Auth0 auth state kullan                         |
| `core/auth/guest.guard.ts`                             | Auth0 auth state kullan                         |
| `core/state/session.store.ts`                          | `isImpersonating` kaldır                        |
| `core/interceptors/error/api-error-handler-service.ts` | 401 handling güncelle                           |
| `features/auth/login/login.ts`                         | Auth0'ya redirect                               |
| `features/auth/register/register.ts`                   | Auth0'ya redirect                               |

### Frontend — Oluşturulacak

| Dosya                            | Açıklama            |
| -------------------------------- | ------------------- |
| `features/auth/setup/setup.ts`   | Tenant setup wizard |
| `features/auth/setup/setup.html` | Setup form template |

### Frontend — Silinecek

| Dosya                                          |
| ---------------------------------------------- |
| `core/auth/cross-tab-auth.channel.ts`          |
| `core/interceptors/credentials.interceptor.ts` |
| `core/auth/auth.interceptor.ts`                |
| `core/auth/impersonation.service.ts`           |

---

## PHASE 2 — ERTELENENLERer

| Özellik                         | Gereksinim                                      | Notlar                                                                                         |
| ------------------------------- | ----------------------------------------------- | ---------------------------------------------------------------------------------------------- |
| **Impersonation**               | Auth0 Organizations veya custom token injection | Mevcut cookie-based impl. tamamen kaldırıldı. Yeniden yazım gerekiyor.                         |
| **Admin kullanıcı oluşturma**   | Auth0 Management API                            | TenantAdmin'in staff ekleyebilmesi için Auth0'da kullanıcı oluşturulmalı + lokal `User` kaydı. |
| **Admin şifre sıfırlama**       | Auth0 Management API                            | SSP (Self-Service Password) veya admin-triggered password change.                              |
| **Auth0 Organizations mapping** | Auth0 Organizations setup                       | Her Tenant = 1 Auth0 Organization. Multi-tenant JWT'de `org_id` claim ile tenant ayırt etme.   |
| **Data migration**              | Manual + scripting                              | Mevcut kullanıcılar için Auth0'da hesap oluşturulması ve `Auth0SubjectId` populate edilmesi.   |

---

## DİKKAT EDİLECEK NOKTALAR

### 1. SuperAdmin Bootstrap (Deployment Adımı)

SuperAdmin'i Auth0 Universal Login üzerinden manuel oluştur:

1. Auth0 dashboard → User Management → Create User
2. Oluşturulan kullanıcının `user_id` değerini kopyala (format: `auth0|abc123`)
3. `appsettings.json` veya user-secrets'a yaz: `SuperAdmin:Auth0SubjectId`
4. `SuperAdminSeeder` bu değeri kullanarak lokal `User` kaydını oluşturur

### 2. Environment Konfigürasyonu

Auth0 bilgileri **hardcoded değil**, environment config'den alınmalı:

- **Backend**: `appsettings.json` → `Auth0:Domain`, `Auth0:Audience`
- **Frontend**: `environment.ts` → `auth0.domain`, `auth0.clientId`, `auth0.audience`
- **Prod secrets**: user-secrets veya Azure Key Vault

### 3. ClaimsTransformation Caching

`IClaimsTransformation.TransformAsync()` her request'te çalışır. DB lookup'ı önlemek için:

- `IMemoryCache` ile 5 dk TTL (key: `user:{auth0SubjectId}`)
- Cache invalidation: kullanıcı profili güncellenince cache temizlenmeli (`IMemoryCache.Remove($"user:{sub}")`)

### 4. CORS Güncellemesi

Cookie authentication ile çalışan `AllowCredentials()` kaldırılabilir. JWT Bearer için standart CORS yeterli.

---

_Son güncelleme: 6 Mart 2026_
