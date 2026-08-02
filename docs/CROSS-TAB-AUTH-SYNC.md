# Cross-Tab Authentication Synchronization

> **Scope:** Frontend only (Angular) — `core/auth/`
>
> **Files:** `cross-tab-auth.channel.ts` · `auth.service.ts` · `auth.interceptor.ts` · `impersonation.service.ts`

---

## Neden Gerekli?

Cookie tarayıcı seviyesinde paylaşılır — aynı tarayıcıdaki tüm tab'lar aynı HttpOnly cookie'yi kullanır. Ancak Angular'ın in-memory state'i (`SessionStore` sinyalleri) her tab'da izole çalışır. Bir tab'da login, logout veya impersonation gerçekleştiğinde diğer tab'lar eski `SessionStore` verisini göstermeye devam eder.

**Cross-tab sync** bu sorunu `BroadcastChannel` API'si ile çözer: bir tab'da gerçekleşen auth değişikliğini diğer tab'lara **sinyal** olarak iletir. Sinyal yalnızca "bir şey değişti" der; hassas veri taşımaz. Alan tab kendi `fetchCurrentUserProfile()` çağrısıyla backend'den güncel state'i çeker.

---

## Kapsam & Limitler

- **Yalnızca aynı tarayıcı, aynı origin.** Farklı tarayıcılar, browser profilleri veya cihazlar arasında sync yapılmaz.
- **At-most-once delivery.** `APP_INITIALIZER` sırasında gelen mesajlar **drop edilir**, kuyruklanmaz veya tekrar gönderilmez. Tab ilk yüklenme tamamlanmadan gelen bir cross-tab event'i kaçırabilir — sonraki kullanıcı eylemi veya sayfa yenileme ile düzelir.
- **Best-effort backend logout.** Kaynak tab'ın `logout()` backend çağrısı (`apiClient.logout()`) fire-and-forget'tir. Başarısız olursa cookie sliding expiration'a kadar geçerli kalır.
- **Dil tercihi sync dışı.** Dil değişikliği cross-tab broadcast **yapmaz** — sadece mevcut tab'ı etkiler (bkz. [onLanguageChange](#tüm-broadcast-noktaları)).

---

## Mimari

```
┌─────── Tab A (kaynak) ───────────────────────────────────────┐
│                                                              │
│  AuthService / ImpersonationService / UserProfile            │
│       │ crossTab.broadcast({ type: '...' })                  │
│       ▼                                                      │
│  CrossTabAuthChannel  ──postMessage──►  BroadcastChannel     │
│                                         'kuyumsmart-auth'    │
└──────────────────────────────────────────────────────────────┘
                              │
                              │ onmessage (same-origin only)
                              ▼
┌─────── Tab B (alıcı) ───────────────────────────────────────┐
│  CrossTabAuthChannel  ◄── messages$ (Observable)             │
│       │                                                      │
│  AuthService.listenCrossTab()                                │
│       │                                                      │
│       ├─ LOGIN / SESSION_UPDATED                             │
│       │    └─ fetchCurrentUserProfile() → SessionStore       │
│       │    └─ /login veya /register'daysa → /home redirect   │
│       │                                                      │
│       └─ LOGOUT                                              │
│            └─ clearSession() + navigate('/login')            │
└──────────────────────────────────────────────────────────────┘
```

---

## Bileşenler

### 1. `CrossTabAuthChannel` — Transport Katmanı

**Dosya:** `core/auth/cross-tab-auth.channel.ts`

Saf transport. Auth mantığı bilmez, sadece mesaj taşır. `AuthService` tarafından inject edilir.

**Mesaj tipi:**

```typescript
export type CrossTabMessageType = "LOGIN" | "LOGOUT" | "SESSION_UPDATED";

export interface CrossTabAuthMessage {
  type: CrossTabMessageType;
}
```

**API:**

| Üye           | Açıklama                                                                                       |
| ------------- | ---------------------------------------------------------------------------------------------- |
| `messages$`   | Diğer tab'lardan gelen mesajları yayımlayan Observable. `fromEvent` + `share()` ile multicast. |
| `broadcast()` | Diğer tab'lara mesaj gönderir. Gönderen tab kendi mesajını **almaz**.                          |

**SSR güvenliği:** `typeof BroadcastChannel === 'undefined'` ise `channel = null`, `messages$ = EMPTY`, `broadcast = no-op`. Platform-safe.

---

### 2. `AuthService` — Orkestrasyon

**Dosya:** `core/auth/auth.service.ts`

Constructor'da `listenCrossTab()` çağrılır ve uygulama ömrü boyunca aktif kalır.

#### Broadcast gönderen metotlar

| Metot                      | Mesaj             | Açıklama                              |
| -------------------------- | ----------------- | ------------------------------------- |
| `login()`                  | `LOGIN`           | Diğer tab'lar oturum açmalı           |
| `logout()`                 | `LOGOUT`          | Diğer tab'lar oturumu kapatmalı       |
| `broadcastSessionUpdate()` | `SESSION_UPDATED` | Profil/impersonation değişti, sync et |

> **`login()` detayı:** Pipe'ın ilk adımında `#loggingOut = false` yapılır — logout sırasında veya hemen sonrasında yapılan login'lerde guard state'inin doğru sıfırlanmasını garanti eder.

#### Mesaj alma akışı (`listenCrossTab`)

```
mesaj geldi
  │
  ├─ #initializing? ──► drop (APP_INITIALIZER henüz bitmedi, mesaj kuyruklanmaz)
  │
  ├─ LOGIN / SESSION_UPDATED
  │    ├─ #loggingOut = false
  │    └─ handleRemoteSessionChange()
  │         ├─ fetchCurrentUserProfile()
  │         │    ├─ SessionStore.setUser() (roller profilden türetilir)
  │         │    ├─ LanguageService.syncFromProfile()
  │         │    └─ SuperAdmin ise → SubscriptionStore güncelle
  │         ├─ hata → catchError → EMPTY (sessiz fail, logout yok)
  │         └─ /login veya /register sayfasındaysa → /home redirect
  │
  └─ LOGOUT
       ├─ #loggingOut? ──► yoksay (idempotent)
       ├─ #loggingOut = true
       ├─ sessionStore.clearSession()
       └─ router.navigate(['/login'])   ← backend çağrısı YOK, broadcast YOK
```

> **Kaynak vs alıcı tab farkı:** Kaynak tab `logout()` çağrıldığında broadcast + local cleanup + backend fire-and-forget (`apiClient.logout()`) yapar. Alıcı tab ise yalnızca local cleanup yapar — backend çağrısı **yapmaz** (zaten kaynak tab yapıyor).

#### Guard sinyalleri

| Sinyal          | Tip      | Amaç                                                                                        |
| --------------- | -------- | ------------------------------------------------------------------------------------------- |
| `#initializing` | `signal` | `APP_INITIALIZER` sırasında gelen 401'lerin logout tetiklemesini önler                      |
| `#loggingOut`   | `signal` | Eşzamanlı 401'ler veya remote LOGOUT'ların logout'u N kez çağırmasını engeller (idempotent) |

Her iki sinyal de `asReadonly()` ile dışarıya expose edilir — interceptor tarafından okunur.

#### `fetchCurrentUserProfile()` — Paylaşılan profil çekme

Bu metot login, cross-tab sync ve app init tarafından ortak kullanılır. Yaptıkları:

1. Backend'den `getProfile()` çağrısı
2. `SessionStore.setUser()` günceller — roller, `storeId` ve `enabledModules` profilden türetildiği için tek yazma yeterlidir
3. `LanguageService.syncFromProfile()` ile dil tercihini senkronize eder
4. SuperAdmin ise `SubscriptionStore.updateSubscriptionState('Active', 'Full', null)` — SuperAdmin'in tenant'ı olmadığı için backend subscription header göndermez; bu satır default `PaymentOnly` state'inin üzerine yazar

---

### 3. `authInterceptor` — 401 Koruması

**Dosya:** `core/auth/auth.interceptor.ts`

Functional interceptor. Cookie auth'ta tek görevi: 401 yanıtlarını yakalayıp logout tetiklemek.

**Kontrol zinciri (401 geldiğinde):**

```
401 yakalandı
  │
  ├─ isApiRequest(url)?       ──► hayır → interceptor çalışmaz (3rd-party URL)
  ├─ isCredentialEndpoint(url)? ──► evet → hata caller'a propagate (login formu yakalar)
  ├─ isInitializing()?        ──► evet → hata caller'a propagate (APP_INITIALIZER yakalar)
  ├─ isLoggingOut()?          ──► evet → hata caller'a propagate (logout zaten işleniyor)
  │
  └─ Tüm guard'lar geçildi → authService.logout() → EMPTY
```

> **Not:** Guard'lardan herhangi biri logout'u engellediğinde 401 hatası sessizce yutulmaz — `throwError()` ile caller'a propagate edilir. Yalnızca son adımda (`logout() + EMPTY`) hata absorbe edilir.

**`isCredentialEndpoint()`:** `/api/Users/identity/*`, `/api/Users/login` ve `/api/Users/register` credential endpoint sayılır. Bu endpoint'lerde 401, geçersiz credentials demektir — cookie expiry değil. Hata login formuna propagate edilir. Tek tanım `@core/constants`'ta yaşar ve `ApiErrorHandler` ile paylaşılır: aynı kuralın iki dosyada iki listeye bölünmesi bir kez birbirinden sapmıştı.

**`isApiRequest()`:** Yalnızca kendi API domain'imize giden isteklerde çalışır (`environment.apiUrl` ve development'ta `environment.localUrl`).

---

### 4. `ImpersonationService` — SuperAdmin Impersonation

**Dosya:** `core/auth/impersonation.service.ts`

SuperAdmin'in bir tenant kullanıcısının oturumunu devralması. Cookie + claim tabanlı, tamamen backend-driven.

| Metot                 | Akış                                                                                                  |
| --------------------- | ----------------------------------------------------------------------------------------------------- |
| `impersonate()`       | API çağrısı → `fetchCurrentUserProfile()` → `broadcastSessionUpdate()` → `/` redirect                 |
| `exitImpersonation()` | API çağrısı → `fetchCurrentUserProfile()` → `broadcastSessionUpdate()` → `/platform/tenants` redirect |

`exitImpersonation()` hata alırsa `authService.logout()` çağırır — güvenli fallback.

---

## Tüm Broadcast Noktaları

| Kaynak                                     | Mesaj             | Tetikleyici                                                       |
| ------------------------------------------ | ----------------- | ----------------------------------------------------------------- |
| `AuthService.login()`                      | `LOGIN`           | `fetchCurrentUserProfile()` tamamlandıktan sonra (`tap`)          |
| `AuthService.logout()`                     | `LOGOUT`          | `clearSession()` çağrılmadan hemen önce                           |
| `UserProfile.onProfileSubmit()`            | `SESSION_UPDATED` | `fetchCurrentUserProfile()` tamamlandıktan sonra (`tap`)          |
| `UserProfile.onCurrencyChange()`           | `SESSION_UPDATED` | `fetchCurrentUserProfile()` tamamlandıktan sonra (`tap`)          |
| `ImpersonationService.impersonate()`       | `SESSION_UPDATED` | `fetchCurrentUserProfile()` tamamlandıktan sonra (`tap`)          |
| `ImpersonationService.exitImpersonation()` | `SESSION_UPDATED` | `fetchCurrentUserProfile()` tamamlandıktan sonra (subscribe next) |

> **`onLanguageChange()` broadcast yapmaz.** `LanguageService.setLanguage()` yeni dili `localStorage`'a yazar ve ardından `location.reload()` ile **yalnızca mevcut tab'ı** yeniden yükler. Diğer tab'lar dil değişikliğini **anında görmez** — ancak bir sonraki sayfa yenileme veya yeni tab açılışında `localStorage`'dan güncel dili okurlar. Broadcast yapılmama sebebi: `location.reload()` zaten mevcut tab'ı güncelliyor ve broadcast diğer tab'larda gereksiz cascade tetikleyebilirdi.

> `UserProfile` bileşeni (`features/user-profile/`) `core/auth/` dışındadır ancak `AuthService.broadcastSessionUpdate()` aracılığıyla bu mekanizmaya katılır.

---

## Güvenlik

| Kural                       | Detay                                                                                                                                                                                                  |
| --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Hassas veri geçmez**      | Mesajlar yalnızca `{ type: string }` içerir — token, kullanıcı bilgisi veya session verisi taşınmaz.                                                                                                   |
| **Same-origin policy**      | `BroadcastChannel` farklı origin'den mesaj almaz. Ek doğrulama gerekmez.                                                                                                                               |
| **Cascade döngüsü yok**     | LOGOUT handler broadcast **yapmaz**; SESSION_UPDATED handler logout **yapmaz**. Döngü imkansız.                                                                                                        |
| **Cookie'ler değişmez**     | HttpOnly, SameSite=Lax, Secure (prod) ayarları bu mekanizmadan bağımsız çalışır.                                                                                                                       |
| **Identity endpoint guard** | Login/register 401'leri logout tetiklemez — interceptor `isCredentialEndpoint()` ile filtreler.                                                                                                          |
| **Fail-safe switch**        | `messages$` loose bir `typeof data.type === 'string'` filtresi kullanır — ancak `listenCrossTab()` içindeki `switch` statement tanınmayan message type'ları sessizce drop eder (default case = no-op). |

---

## Test Senaryoları

| #   | Senaryo                                      | Beklenen Sonuç                                              |
| --- | -------------------------------------------- | ----------------------------------------------------------- |
| 1   | Tab A logout → Tab B                         | Tab B state temizler, `/login`'e yönlenir                   |
| 2   | Tab A login → Tab B (dashboard'da)           | Tab B profili günceller, sayfada kalır                      |
| 3   | Tab A login → Tab B (login sayfasında)       | Tab B `/home`'e yönlenir                                    |
| 4   | Tab A farklı kullanıcı ile login             | Tüm tab'lar yeni kullanıcıyı gösterir                       |
| 5   | Tab A impersonate / exit                     | Diğer tab'larda banner anında görünür / kaybolur            |
| 6   | Tab A para birimi veya profil güncelle       | Diğer tab'lar yeni değerleri yansıtır                       |
| 7   | Remote session sync sırasında network hatası | Sessiz fail — logout tetiklenmez, tab mevcut state'te kalır |
| 8   | Hızlı ardışık login/logout                   | `#loggingOut` guard — tutarlı final state                   |
| 9   | SSR veya BroadcastChannel desteği yok        | Graceful degradation — hiçbir şey kırılmaz                  |
| 10  | 401 login sayfasında (kötü credentials)      | Logout tetiklenmez, hata login formuna propagate edilir     |

---

## Future Considerations

- **Service Worker entegrasyonu:** Proje şu anda manifest-only PWA olarak yapılandırılmış, Service Worker kullanılmıyor. Gelecekte Service Worker eklenirse cookie yönetimiyle etkileşimi test edilmeli. `BroadcastChannel` Service Worker context'inde de çalışır — mevcut yapı yalnızca tab'lar arası iletişim için tasarlanmıştır.

- **Tab-specific state:** Şu anda tüm tab'lar aynı oturumu senkronize ediyor. Gelecekte tab-specific tercihler (farklı tab'da farklı sayfa filtresi vb.) gerekirse, mesaj yapısına `tabId` eklenebilir.

- **Visibility API optimizasyonu:** Arka plan tab'ları `SESSION_UPDATED` aldığında hemen `fetchCurrentUserProfile()` yapıyor. `document.visibilityState === 'hidden'` olan tab'lar için bu çağrı tab ön plana gelene kadar ertelenebilir — gereksiz network trafiğini azaltır.

- **Multi-account desteği:** Farklı tarayıcı profilleri yerine aynı profilde birden fazla hesap desteklenirse, mesaj yapısına `userId` eklenmesi ve tab'ların yalnızca kendi oturumlarını sync etmesi gerekir.
