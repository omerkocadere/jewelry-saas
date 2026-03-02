# Cross-Tab Authentication Synchronization

> **Status**: Implemented  
> **Scope**: Frontend only (Angular) — Backend değişikliği yok

---

## 1. Problem

Cookie browser-level paylaşılıyor ama Angular in-memory state (`SessionStore` sinyalleri) tab başına izole. Bir tab'da logout/login/impersonation değişikliği yapıldığında diğer tab'lar habersiz kalıyor.

## 2. Çözüm: BroadcastChannel API

`BroadcastChannel('kuyumsmart-auth')` ile tab'lar arası sinyal gönderimi. Channel sadece **"bir şey değişti"** mesajı taşır — hassas veri geçmez. Alan tab `fetchCurrentUserProfile()` yaparak state'ini güncelleyir.

```
Tab A ──broadcast──► BroadcastChannel('kuyumsmart-auth') ──onmessage──► Tab B
                     (Same HttpOnly Cookie shared by browser)
```

**SSR/test safe**: `typeof BroadcastChannel !== 'undefined'` guard. Desteklenmiyorsa `messages$ = EMPTY`, `broadcast = no-op`.

## 3. Mesaj Tipleri

| Mesaj             | Ne Zaman Gönderilir                                      | Alan Tab Ne Yapar                                  |
| ----------------- | -------------------------------------------------------- | -------------------------------------------------- |
| `LOGIN`           | `AuthService.login()` başarılı olunca                    | `fetchCurrentUserProfile()` → state güncelle       |
| `LOGOUT`          | `AuthService.logout()` çağrılınca                        | State temizle, `/login`'e navigate (API çağrısı ✗) |
| `SESSION_UPDATED` | Profil güncelleme veya impersonation değişikliği sonrası | `fetchCurrentUserProfile()` → state güncelle       |

### Broadcast Noktaları

| Kaynak                                     | Mesaj             | Nasıl                                         |
| ------------------------------------------ | ----------------- | --------------------------------------------- |
| `AuthService.login()`                      | `LOGIN`           | `tap()` içinde otomatik                       |
| `AuthService.logout()`                     | `LOGOUT`          | State temizlemeden hemen önce                 |
| `UserProfile.onProfileSubmit()`            | `SESSION_UPDATED` | `authService.broadcastSessionUpdate()` çağrır |
| `ImpersonationService.impersonate()`       | `SESSION_UPDATED` | `authService.broadcastSessionUpdate()` çağrır |
| `ImpersonationService.exitImpersonation()` | `SESSION_UPDATED` | `authService.broadcastSessionUpdate()` çağrır |

> `onLanguageChange()` → broadcast **yapılmaz**. `location.reload()` cascade riski var. `visibilitychange` failsafe yeterli.

## 4. Dosya Değişiklikleri

### 4.1 `core/auth/cross-tab-auth.channel.ts` — YENİ

Pure transport. `fromEvent` + `share()` (multi-subscriber safe). SSR guard. ~45 satır.

### 4.2 `core/auth/auth.service.ts` — GÜNCELLEME

- **Yeni inject'ler**: `CrossTabAuthChannel`, `DestroyRef`, `DOCUMENT`
- **Constructor**: `listenCrossTab()` + `listenVisibility()` başlatır
- **`login()`**: Son `tap()`'te `LOGIN` broadcast
- **`logout()`**: State temizlemeden önce `LOGOUT` broadcast
- **`broadcastSessionUpdate()`**: Public metot — component/service'ler çağırır
- **`listenCrossTab()`**: `messages$` → `#initializing`/`#loggingOut` guard → switch handler
- **`listenVisibility()`**: `visibilitychange` → 60s throttle → `fetchCurrentUserProfile()`
- **`handleRemoteLogout()`**: `#loggingOut = true` → clearSession → navigate('/login'). API çağrısı ve broadcast YOK (cascade önleme)
- **`handleRemoteSessionChange()`**: `fetchCurrentUserProfile()` → error'da sessiz fail (`catchError → EMPTY`)

### 4.3 `core/auth/auth.interceptor.ts` — 1 SATIR

`isLoggingOut()` guard eklendi — remote logout sırasında 401 interceptor'ın gereksiz ikinci logout tetiklemesini önler.

### 4.4 `core/auth/impersonation.service.ts` — 2 SATIR

`impersonate()` ve `exitImpersonation()` sonrası `authService.broadcastSessionUpdate()` çağrısı.

### 4.5 `features/user-profile/user-profile.ts` — 2 SATIR

`onProfileSubmit()` success handler'da `fetchCurrentUserProfile()` sonrası `authService.broadcastSessionUpdate()`.

### 4.6 `core/auth/index.ts` — 1 SATIR

`export * from './cross-tab-auth.channel'` barrel export.

## 5. Edge Cases

| Case                          | Çözüm                                                                                       |
| ----------------------------- | ------------------------------------------------------------------------------------------- |
| Tab arka planda mesaj kaçırma | `visibilitychange` failsafe (60s throttle)                                                  |
| Cascade logout                | `handleRemoteLogout()` broadcast YAPMAZ. `handleRemoteSessionChange()` sadece 401'de logout |
| Interceptor yarışı            | `isLoggingOut()` guard                                                                      |
| Hızlı login/logout            | `#loggingOut` guard ile idempotent                                                          |
| SSR / test                    | `typeof BroadcastChannel` guard → graceful degradation                                      |

## 6. Güvenlik

- Hassas veri geçmez — sadece `{ type: 'LOGOUT' }` gibi sinyal mesajları
- Same-origin policy — farklı domain mesaj alamaz
- Cookie ayarları değişmez — HttpOnly, SameSite=Lax, Secure (prod)
- Cascade koruması — sonsuz döngü riski sıfır

## 7. Test Senaryoları

| #   | Senaryo                | Beklenen Sonuç                       |
| --- | ---------------------- | ------------------------------------ |
| 1   | Cross-tab logout       | Diğer tab `/login`'e yönlenir        |
| 2   | Cross-tab login        | Diğer tab profil günceller           |
| 3   | Farklı user login      | Tüm tab'lar son user'ı gösterir      |
| 4   | Impersonation sync     | Diğer tab'da banner görünür/kaybolur |
| 5   | Tab arka plandan dönüş | 60s sonra profil re-fetch            |
| 6   | Geçici network hatası  | Sessiz fail, logout OLMAZ            |
| 7   | Hızlı login/logout     | Tutarlı final state                  |
