# Cookie Authentication Architecture

> Reference guide for KuyumSmart's cookie-based authentication system.
> Describes the implemented architecture across backend (.NET 10) and frontend (Angular 21).

---

## Overview

KuyumSmart uses **HttpOnly cookie-based authentication** on ASP.NET Core Identity. Every account endpoint is the app's
own (`Api/Endpoints/Users.cs`): sign-in is `POST /api/Users/login`, which always signs in with the cookie. None of
Identity's own endpoints (`MapIdentityApi`) are mapped. `AccountRoutesTests` fails if one of the bundle's handlers is
mapped under any prefix, or if any backend source calls `MapIdentityApi<`.

> "We recommend using cookies in browser-based applications, because, by default, the browser automatically handles them without exposing them to JavaScript."
> — [Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-api-authorization)

**Key characteristics:**

- **No tokens in the frontend** — browser manages the HttpOnly cookie automatically
- **No refresh mechanism** — sliding expiration (7 days) replaces the refresh token flow
- **No Authorization header** — cookie is sent by the browser on every request
- **A bearer scheme nothing issues** — `AddIdentityApiEndpoints` registers `BearerScheme` beside the cookie and makes their composite the default. Sign-in and sign-out default to the cookie instead (`IdentityServiceExtensions`, pinned by `AuthenticationSchemesTests`), so even a sign-in that names no scheme writes the cookie and no bearer token is ever minted. Authenticate and challenge stay the composite's, whose challenge is the `401` (`WWW-Authenticate: Bearer`) every anonymous API call gets; replacing the registration would change that for every endpoint.

---

## Cookie Configuration

**File**: `src/backend/Infrastructure/Identity/IdentityServiceExtensions.cs`

| Setting               | Value                                            | Rationale                                                                                                  |
| --------------------- | ------------------------------------------------ | ---------------------------------------------------------------------------------------------------------- |
| `Cookie.Name`         | `.KuyumSmart.Auth`                               | Custom name — avoids leaking framework info (`.AspNetCore.Identity.Application`)                           |
| `Cookie.HttpOnly`     | `true` (default)                                 | JavaScript cannot access the cookie (XSS protection)                                                       |
| `Cookie.SameSite`     | **`Lax`** (production), **`None`** (development) | Lax = CSRF protection in prod. None in dev because frontend (localhost:4201) ≠ API origin (different port) |
| `Cookie.SecurePolicy` | `Always`                                         | HTTPS enforced everywhere. API is behind Cloudflare in dev, infra HTTPS in prod                            |
| `ExpireTimeSpan`      | **7 days**                                       | Shorter than 14-day default — limits stolen-cookie exposure. B2B users access daily, weekend gap is OK     |
| `SlidingExpiration`   | `true`                                           | Each request in the second half of the window resets the 7-day timer. Active users are never logged out    |
| `OnRedirectToLogin`   | **Not overridden** (.NET 10 default)             | .NET 10 breaking change: API endpoints automatically return 401/403 instead of redirecting                 |

### Sliding Expiration — How It Works

```
User logs in Monday 09:00 → cookie expires next Monday 09:00 (7 days)
User makes request Thursday 15:00 (past midpoint) → timer resets to next Thursday 15:00
Result: Active user is never logged out mid-session
```

**Why not 14 days?** Shorter window limits exposure from a stolen cookie. B2B store employees access the app daily — a 7-day inactivity window covers weekend gaps without security concern.

### Development vs Production SameSite

- **Production**: `SameSite=Lax` — frontend and API are same-origin. Lax blocks cross-site POST (CSRF protection).
- **Development**: `SameSite=None` + `Secure=Always` — frontend and API are cross-origin (e.g. `localhost:4201` vs. `https://api.kuyumsmart.com` or a different localhost port). Lax would block the cookie on cross-origin Fetch. `None` requires `Secure` flag — browsers silently reject `None` without it.

---

## SecurityStamp Validation

**Interval**: 3 minutes (default is 30)

SecurityStamp changes when: password changed, email changed, role changed (Identity's `AddToRoleAsync`/`RemoveFromRolesAsync` call `UpdateUserAsync` → `UpdateSecurityStampInternal` internally), external login added/removed, 2FA toggled. On the next request after the validation interval, the middleware re-validates the stamp against the database. If it doesn't match, **all active sessions for that user are invalidated**.

This is the primary revocation mechanism. Password change → all sessions expire within 3 minutes. Trade-off: one DB query per user per 3 min — negligible for OLTP workloads.

### Impersonation Claim Preservation

`SecurityStampValidatorOptions.OnRefreshingPrincipal` callback copies the `impersonator_id` claim from the old principal to the new one during stamp revalidation. Without this, the first stamp check after 3 minutes would strip the runtime-only `impersonator_id` claim — the impersonation banner would disappear on page refresh even though the session is still active.

---

## Identity & Claims

**File**: `src/backend/Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs`

### Claims in the Cookie

| Claim             | Source             | Notes                                                                   |
| ----------------- | ------------------ | ----------------------------------------------------------------------- |
| `NameIdentifier`  | UserId             | Auto by Identity                                                        |
| `Name`            | UserName/Email     | Auto by Identity                                                        |
| `Email`           | Email              | Auto by Identity                                                        |
| `SecurityStamp`   | SecurityStamp hash | Auto by Identity — used for revalidation                                |
| `Role`            | All user roles     | Auto by Identity                                                        |
| `GivenName`       | FirstName          | Custom — added by `ApplicationUserClaimsPrincipalFactory`               |
| `Surname`         | LastName           | Custom                                                                  |
| `MobilePhone`     | PhoneNumber        | Custom                                                                  |
| `tenant_id`       | TenantId           | Custom — null for SuperAdmin (the request runs in the platform scope)   |
| `impersonator_id` | Runtime only       | Custom — added during impersonation, preserved by OnRefreshingPrincipal |

**Not included as claim**: `PreferredCurrency` — mutable tenant setting, must be fresh from DB each request.

### Custom Claim Types

```csharp
// ClaimsPrincipalExtensions.cs (uses C# 14 extension block syntax)
public const string TenantIdClaimType = "tenant_id";
public const string ImpersonatorIdClaimType = "impersonator_id";
```

### CurrentUser Service

`ICurrentUser` is a **scoped service** that reads claims from `HttpContext.User`:

```csharp
// Properties available via ICurrentUser (injected into handlers):
UserId, UserName, Email, FirstName, LastName, PhoneNumber
Roles, IsAuthenticated, IsTenantAdmin, IsSuperAdmin
TenantId    // null for SuperAdmin — for authorization; whose rows is the data scope (IDataScope)
ImpersonatorId  // null if not impersonating
```

---

## Password & Lockout Policy

| Setting                | Value                             |
| ---------------------- | --------------------------------- |
| RequireDigit           | `false`                           |
| RequireLowercase       | `false`                           |
| RequireUppercase       | `false`                           |
| RequireNonAlphanumeric | `false`                           |
| RequiredLength         | `6` (only active constraint)      |
| Longest password       | `256`, the login's ceiling        |
| RequiredUniqueChars    | `0` (disabled)                    |
| Lockout after          | 5 failed attempts → 5 min lockout |
| RequireConfirmedEmail  | `false` (SMTP not configured yet) |
| RequireUniqueEmail     | `true`                            |

> Complexity rules are intentionally disabled. Brute-force protection is provided by the lockout policy above.
> Every password the app sets — a new user, a registration, a new tenant's admin, a SuperAdmin, an admin's reset, the
> owner's own change and the SuperAdmin seeded from configuration — is held to one rule, `PasswordRules`
> (`PasswordRuleBuilder.NewPassword`): at least 6 and at most 256 characters, the longest the login accepts, so no
> account can be given a password it could never sign in with. A seeded password outside it stops startup. The Angular
> twin is `core/constants/password.constants.ts`, read by `newPassword()`; `PasswordRulesTests` finds every command
> that sets a password and reads the two Angular numbers, so neither side drifts unseen.

## Login Flow

```
┌──────────────────────────────────────────────────────────────────────┐
│  Angular (login.ts)                                                  │
│  ① User submits email + password                                     │
│  ② authManager.login(LoginCommand)                                   │
│     └→ POST /api/Users/login   Body: { email, password }             │
│                                                                      │
│  ASP.NET Core (LoginCommand → UserAuthService.LoginAsync)            │
│  ③ CheckPasswordSignInAsync (lockout) → SessionVersion + 1           │
│     → SignInAsync(user, isPersistent: true), cookie scheme           │
│  ④ Set-Cookie: .KuyumSmart.Auth=<encrypted>; HttpOnly; Secure; ...   │
│     Response body is EMPTY (204 No Content)                          │
│                                                                      │
│  Angular (auth-manager.ts)                                           │
│  ⑤ then GET /api/Users/profile                                       │
│     Browser automatically sends the cookie                           │
│  ⑥ Response: UserProfileDto → SessionStore.setUser()                 │
│  ⑦ LanguageManager.syncFromProfile()                                 │
│  ⑧ crossTab.broadcast({ type: 'LOGIN' })                            │
│  ⑨ Router navigates to returnUrl or /home                            │
└──────────────────────────────────────────────────────────────────────┘
```

The sign-in's steps, timing equalization and session version: [CONCURRENT-SESSION-LIMIT.md](CONCURRENT-SESSION-LIMIT.md) §Login flow.

---

## Password Change

`POST /api/Users/change-password` (`ChangePasswordCommand`): any signed-in account, its own password, the current one
to prove it.

- **Every session ends.** `UserManager.ChangePasswordAsync` rotates the security stamp, so every cookie of the account,
  the asking one included, fails its next 3-minute check; `SessionVersion` does not move. The SPA signs the asking
  device out at once and asks for the new password.
- **A wrong current password is a 400 on `currentPassword`**, never a 401: `auth.interceptor` would read a 401 as a
  session that ended and sign the user out for a typo.
- **Its own rate limit** (`RateLimitPolicies.PasswordChange`, per user): a wrong guess does not count towards the
  lockout, so nothing else slows a session that is not the owner's.
- The new password follows `PasswordRules`, like every password the app sets.
- **Whatever the subscription.** A suspended or payment-only tenant still changes its own password: `POST` on exactly
  this path is on `SubscriptionStatusMiddleware`'s whitelist, because a security act is never gated by billing.
- **Never while impersonating.** A SuperAdmin acting as the user is refused with a 403
  (`User.Password.ImpersonatedChange`), whatever password they type: the secret is the user's
  ([IMPERSONATION.md](IMPERSONATION.md)).
- **An admin's reset is for other accounts.** `POST /api/Users/{id}/reset-password` asks for no current password, so it
  refuses the caller's own id (`User.Password.ResetOwn`, 403): an admin changes their own here. It has a per-user
  budget of its own (`RateLimitPolicies.PasswordReset`).

---

## Logout Flow

```
┌──────────────────────────────────────────────────────────────────────┐
│  Angular (auth.service.ts)                                           │
│  ① Guard: if already logging out, return (concurrent 401 protection) │
│  ② Set #loggingOut signal to true                                    │
│  ③ crossTab.broadcast({ type: 'LOGOUT' })                           │
│  ④ SessionStore.clearSession() — immediate local cleanup             │
│  ⑤ Router.navigate(['/login']) — user sees login page instantly      │
│  ⑥ Fire-and-forget: POST /api/Users/logout                          │
│     └→ catchError(() => EMPTY) — if backend unreachable, no-op       │
│                                                                      │
│  ASP.NET Core (Users.cs)                                             │
│  ⑦ SignInManager.SignOutAsync() — clears cookie server-side          │
│     Set-Cookie: .KuyumSmart.Auth=; expires=epoch                     │
└──────────────────────────────────────────────────────────────────────┘
```

**Design decision**: Local state clears first for responsive UX. Backend call is fire-and-forget. If the backend is unreachable, the cookie expires naturally after 7 days of inactivity.

### Who Calls `logout()`?

All six call sites are legitimate — `authService.logout()` is the single entry point:

| #   | Trigger                                                                    | Location                              |
| --- | -------------------------------------------------------------------------- | ------------------------------------- |
| 1   | User menu (AppShell)                                                        | `core/layout/app-shell.ts`            |
| 2   | Password change (force re-auth with new password)                           | `features/user-profile/user-profile.ts` |
| 3   | `exitImpersonation()` error fallback (safety net)                           | `core/auth/impersonation-manager.ts`  |
| 4   | 401 response (cookie expired)                                               | `core/auth/auth.interceptor.ts`       |
| 5   | Session takeover (`X-Session-Takeover` header)                              | `core/auth/auth.interceptor.ts`       |
| 6   | Remote LOGOUT broadcast from another tab — local cleanup only, no backend call | `core/auth/auth-manager.ts`        |

### Backend Endpoint Design

`POST /api/Users/logout` is 3 lines (`SignInManager.SignOutAsync()` → `Ok`) with deliberate choices:

- **`AllowAnonymous`** — a user with an expired/invalid cookie must still be able to POST logout and get 200 back; otherwise the interceptor would 401 on logout itself, looping. `SignOutAsync()` on an anonymous request is a no-op beyond cookie deletion — harmless.
- **Logout does not increment `SessionVersion`** — it only clears the current device's cookie; other devices are unaffected. See [CONCURRENT-SESSION-LIMIT.md](CONCURRENT-SESSION-LIMIT.md).
- Admin "force logout" is covered implicitly via SecurityStamp rotation (password reset invalidates all sessions within the 3-minute revalidation window).

---

## App Initialization (Session Restore)

**File**: `src/angular/src/app/core/auth/auth.service.ts`

Three sequential `provideAppInitializer()` calls run before the app renders:

1. **Load translations** → prevents flash of untranslated content
2. **Apply theme** → sets theme class before any render
3. **Restore auth session**:

```typescript
initialize(): Observable<void> {
  this.#initializing.set(true);   // Signal to auth interceptor: don't logout on 401
  return this.fetchCurrentUserProfile().pipe(
    map(() => void 0),
    catchError(() => EMPTY),       // No cookie or expired → silent fail
    finalize(() => this.#initializing.set(false)),
  );
}
```

- **Cookie valid**: profile fetched → SessionStore populated → user is authenticated
- **No cookie / expired**: `catchError` eats the 401 → app renders → route guards redirect to `/login`
- `#initializing` signal prevents the auth interceptor from triggering logout on this expected 401

---

## Interceptor Chain

**File**: `src/angular/src/app/app.config.ts`

```
Credentials → Language → Auth → Loading → SubscriptionStatus → Error
```

| #   | Interceptor                     | Responsibility                                         |
| --- | ------------------------------- | ------------------------------------------------------ |
| 1   | `credentialsInterceptor`        | `withCredentials: true` on all requests — cookie flows |
| 2   | `languageInterceptor`           | `Accept-Language` header for backend localization      |
| 3   | `authInterceptor`               | 401 → logout (with init/logout/credential guards)      |
| 4   | `subscriptionStatusInterceptor` | Reads `X-Subscription-*` headers from every response   |
| 5   | `errorInterceptor`              | Parses error body, routes to toast/dialog/store        |

### credentialsInterceptor — Why First?

```typescript
export const credentialsInterceptor: HttpInterceptorFn = (req, next) => next(req.clone({ withCredentials: true }));
```

Without `withCredentials: true`, the browser **will not send** HttpOnly cookies in cross-origin requests and **will not save** `Set-Cookie` headers from responses. Every request returns 401. This must run before all other interceptors.

**Requires**: CORS `AllowCredentials()` on the backend.

### authInterceptor — 401 Handling

**Only responsibility**: handle 401 responses.

Four guards prevent false-positive logouts:

| Guard                  | Prevents                                                                       |
| ---------------------- | ------------------------------------------------------------------------------ |
| `isInitializing()`     | 401 during `provideAppInitializer` — expected when there's no cookie           |
| `isLoggingOut()`       | Concurrent 401s from N in-flight requests triggering N logout calls            |
| `isCredentialEndpoint()` | `/api/Users/login`, `/api/Users/register` return 401 for bad credentials — not a session expiry |
| `SESSIONLESS` context token | A paired TV's requests (`/api/PriceScreens/screen*`, set by `screenRequest()`) return 401 to a TV that is not paired — its own answer, not a staff session ending |

```typescript
// Simplified logic:
if (error.status === 401 && !initializing && !loggingOut && !credentialEndpoint && !sessionless) {
  authService.logout();
  return EMPTY;
}
return throwError(() => error); // Let the login and register forms handle their own 401
```

### `withNoXsrfProtection()` — Explicit XSRF Opt-Out

Angular's `withNoXsrfProtection()` is registered in `provideHttpClient()` — an explicit opt-out from Angular's built-in XSRF token handling. This is intentional because the backend has no `UseAntiforgery()`. See [CSRF Protection](#csrf-protection) below.

---

## Impersonation

**Pattern**: `impersonator_id` claim in the cookie (ABP-style) — no backup cookie, no sessionStorage tokens.

### Impersonate (SuperAdmin → Target User)

```
┌──────────────────────────────────────────────────────────────────────┐
│  Angular (impersonation.service.ts)                                  │
│  ① POST /api/Impersonation/{userId}  [requires SuperAdmin]            │
│                                                                      │
│  ASP.NET Core (ImpersonateUserCommand handler)                       │
│  ② Validate: caller is SuperAdmin, target is not SuperAdmin, has     │
│     tenant                                                           │
│  ③ Build ClaimsPrincipal for target user (via ClaimsPrincipalFactory)│
│  ④ Add impersonator_id claim = SuperAdmin's userId                   │
│  ⑤ HttpContext.SignInAsync(ApplicationScheme, principal,              │
│     IsPersistent=false) → session cookie (ends on browser close)     │
│  ⑥ Response: 204 NoContent                                          │
│                                                                      │
│  Angular                                                             │
│  ⑦ switchMap → fetchCurrentUserProfile()                             │
│     → profile.isImpersonating = true → SessionStore updates          │
│  ⑧ broadcastSessionUpdate() → other tabs sync                       │
│  ⑨ Router.navigate(['/'])                                            │
└──────────────────────────────────────────────────────────────────────┘
```

### Exit Impersonation (Target User → SuperAdmin)

```
┌──────────────────────────────────────────────────────────────────────┐
│  Angular (impersonation.service.ts)                                  │
│  ① POST /api/Impersonation/exit  [requires auth, NOT SuperAdmin      │
│     policy — the current identity is the impersonated user]          │
│                                                                      │
│  ASP.NET Core (ExitImpersonationCommand handler)                     │
│  ② Read impersonator_id claim from current cookie                    │
│  ③ Find SuperAdmin by ID (IdentityDirectory, platform scope)         │
│  ④ SignInManager.SignInAsync(admin, isPersistent: true)               │
│     → persistent cookie restored (7-day sliding)                     │
│  ⑤ Response: 204 NoContent                                           │
│                                                                      │
│  Angular                                                             │
│  ⑥ switchMap → fetchCurrentUserProfile()                             │
│     → profile.isImpersonating = false → SessionStore updates         │
│  ⑦ broadcastSessionUpdate() → other tabs sync                       │
│  ⑧ Router.navigate(['/platform/tenants'])                            │
│  ⑨ On error: authService.logout() (safety fallback)                  │
└──────────────────────────────────────────────────────────────────────┘
```

### Why Session Cookie for Impersonation?

`IsPersistent = false` → cookie is deleted when the browser closes. This prevents accidentally remaining in an impersonated session. The SuperAdmin's original session is restored as persistent (7-day sliding) on exit.

### Why No Backup Cookie?

- Cookie size risk: SuperAdmin ticket (~2-4KB) + impersonated cookie → may exceed 4KB limit
- Serialization complexity (`TicketSerializer` + `IDataProtector`)
- Race condition risk with orphaned backup cookies on network failure
- Tab concurrency issues
- ABP.io uses this exact claim-based pattern

### Frontend State

`ImpersonationService` has **zero client-side state**. `isImpersonating` is derived from the backend profile via `SessionStore`:

```typescript
readonly isImpersonating = this.sessionStore.isImpersonating;
// isImpersonating is a computed signal: user?.isImpersonating ?? false
```

On page refresh, `AuthService.initialize()` → `fetchCurrentUserProfile()` restores everything from the cookie. No sessionStorage, no client-side metadata.

---

## Cross-Tab Synchronization

**File**: `src/angular/src/app/core/auth/cross-tab-auth.channel.ts`
**Detailed doc**: `docs/auth/CROSS-TAB-AUTH-SYNC.md`

Uses the native browser `BroadcastChannel` API (channel name: `kuyumsmart-auth`). SSR-safe — gracefully no-ops when `BroadcastChannel` is undefined.

### Message Types

| Event             | Trigger                          | Receiver Action                                      |
| ----------------- | -------------------------------- | ---------------------------------------------------- |
| `LOGIN`           | User logged in on another tab    | Fetch profile, redirect from login/register to /home |
| `LOGOUT`          | User logged out on another tab   | Clear session, redirect to /login                    |
| `SESSION_UPDATED` | Profile or impersonation changed | Fetch profile, redirect from guest pages to /home    |

**Design**: The channel only carries a signal ("something changed") — no sensitive data. Each tab fetches fresh state from the backend via `fetchCurrentUserProfile()`.

---

## Route Guards

All guards use `CanMatchFn` — evaluated **before** route matching, so lazy bundles are never downloaded for unauthorized users.

| Guard             | Checks              | Redirects To         | Applied To                          |
| ----------------- | ------------------- | -------------------- | ----------------------------------- |
| `authGuard`       | `isAuthenticated()` | `/login?returnUrl=…` | App shell children + `/kiosk` route |
| `guestGuard`      | `isAuthenticated()` | `/home`              | `/login`, `/register`               |
| `superAdminGuard` | `isSuperAdmin()`    | `/home`              | `/platform` route (lazy boundary)   |
| `adminGuard`      | `isTenantAdmin()`   | `/home`              | `/admin` route (lazy boundary)      |

---

## CORS Configuration

**File**: `src/backend/Api/Extensions/CorsExtensions.cs`

| Environment | Origins                                     | Credentials        | Exposed Headers                                                             |
| ----------- | ------------------------------------------- | ------------------ | --------------------------------------------------------------------------- |
| Development | `SetIsOriginAllowed(_ => true)` (any)       | `AllowCredentials` | `X-Subscription-Status`, `X-Access-Level`, `X-Days-Remaining`, `X-Is-Trial` |
| Production  | `WithOrigins(allowedOrigins)` (strict list) | `AllowCredentials` | Same                                                                        |

**`AllowCredentials()` is mandatory** for cookie auth. Without it, the browser won't send cookies in cross-origin requests and won't save `Set-Cookie` headers.

**ForwardedHeaders**: Applied before CORS middleware. Trusts `X-Forwarded-For` and `X-Forwarded-Proto` for reverse proxy (Cloudflare, nginx, load balancer).

---

## CSRF Protection

KuyumSmart does **not** use `UseAntiforgery()` or `withXsrfConfiguration()`. This is an intentional security design.

### Why No Antiforgery?

1. **`UseAntiforgery()` only validates `[FromForm]` endpoints** — the vast majority of KuyumSmart endpoints use `[FromBody]` JSON. The few `[FromForm]` endpoints (product create/update with image upload) have `.DisableAntiforgery()` applied explicitly because antiforgery tokens add complexity for multipart uploads with no meaningful security benefit given the other layers below
2. **`SameSite=Lax`** blocks cross-site POST submissions (the primary CSRF attack vector)
3. **`Content-Type: application/json`** is not a "simple request" — it requires a CORS preflight, which CORS blocks for unauthorized origins
4. **CORS `AllowCredentials()` + explicit origins** — only whitelisted origins can make credentialed requests
5. **Angular's `withNoXsrfProtection()`** — explicit opt-out in `provideHttpClient()`; Angular's XSRF handling is unnecessary without server-side antiforgery

### Defense Layers

| Layer                                        | Protection                                | Status    |
| -------------------------------------------- | ----------------------------------------- | --------- |
| `SameSite=Lax` (prod) / `None` (dev)         | Cross-site POST blocked in production     | ✅ Active |
| `Content-Type: application/json`             | Not a simple request → preflight required | ✅ Auto   |
| CORS `AllowCredentials()` + explicit origins | Only whitelisted origins                  | ✅ Active |
| `HttpOnly` cookie                            | XSS cannot steal the cookie               | ✅ Active |

> **Microsoft Learn**: "For web APIs that are called by a browser, the most common defense is the cookie SameSite attribute."

---

## SessionStore (Frontend State)

**File**: `src/angular/src/app/core/state/session.store.ts`

`#user` is the only writable signal. Everything below is `computed` from it, so a single
`setUser()` updates the whole session and nothing can be left holding the previous identity's data.

| Name              | Source                                              |
| ----------------- | --------------------------------------------------- |
| `user`            | Backend profile response (the one writable signal)  |
| `isAuthenticated` | `user !== null && !!user.email`                     |
| `isTenantAdmin`   | `user.roles` includes `AppRoles.TenantAdmin`        |
| `isSuperAdmin`    | `user.roles` includes `AppRoles.SuperAdmin`         |
| `isStoreStaff`    | `user.roles` includes `AppRoles.StoreStaff`         |
| `isStockOfficer`  | `user.roles` includes `AppRoles.StockOfficer`       |
| `isAnyAdmin`      | `isTenantAdmin() \|\| isSuperAdmin()`               |
| `canManageStore`  | `isTenantAdmin() \|\| isStockOfficer()`             |
| `storeId`         | `user?.storeId ?? null` (store-scoped roles only)   |
| `enabledModules`  | `user?.enabledModules ?? []` (tenant plan modules)  |
| `isImpersonating` | `user?.isImpersonating ?? false`                    |
| `userInitials`    | `firstName[0] + lastName[0]`                        |

Store-scoped checks take an argument, so they are methods rather than signals:
`canEditProduct(storeId)`, `canMarkSold(storeId)`, `canUseModule('Core')`.

**Single source of truth**: All auth state derives from the backend profile. No client-side token storage, no localStorage, no sessionStorage. Gating is by **role and plan module** — there is no permission-string API.

---

## Error Handling by Status Code

**File**: `src/angular/src/app/core/interceptors/error/api-error-handler-service.ts`

| Status | Handler                | Notes                                                                                                       |
| ------ | ---------------------- | ----------------------------------------------------------------------------------------------------------- |
| 401    | Auth interceptor       | Error interceptor sees 401 first (does nothing, re-throws), auth interceptor catches it and triggers logout |
| 400    | ApiErrorHandler toast     | FluentValidation errors from `ValidationBehaviour`                                                          |
| 402    | Redirect to `/payment` | Subscription inactive — no toast, SubscriptionStore handles banner                                          |
| 403    | Toast                  | If suspended write attempt: "operations disabled"; else "access denied"                                     |
| 404    | Toast                  | Dynamic detail from error body                                                                              |
| 409    | Toast                  | E.g., "Product already exists"                                                                              |
| 500    | Error dialog           | Title + detail in modal                                                                                     |
| 0      | Error dialog           | Network error: "Cannot reach the server"                                                                    |

**A 401 is `auth.interceptor`'s alone**: `ApiErrorHandler` shows nothing for it. A login's 401 reaches the login form
because `isCredentialEndpoint()` (an exact `URL.pathname` match) keeps the interceptor from logging out on it.

---

## API Endpoints

None of ASP.NET Identity's own endpoints are mapped (`AccountRoutesTests`). Every route below is the app's own.

### Custom User Endpoints

| Method | Path                  | Auth Required       | Notes                               |
| ------ | --------------------- | ------------------- | ----------------------------------- |
| POST   | `/api/Users/register` | ❌                  | Custom registration with validation (403 while `Registration:Enabled=false` — sales-led onboarding) |
| GET    | `/api/Users/profile`  | ✅                  | Current user profile                |
| PUT    | `/api/Users/profile`  | ✅                  | Update profile                      |
| PATCH  | `/api/Users/language` | ✅                  | Update preferred language           |
| POST   | `/api/Users/change-password` | ✅           | Own password; rate-limited per user (§Password Change) |
| POST   | `/api/Users/logout`   | ❌ (AllowAnonymous) | Clears auth cookie                  |

### Impersonation Endpoints

| Method | Path                          | Auth Required | Notes                                           |
| ------ | ----------------------------- | ------------- | ----------------------------------------------- |
| POST   | `/api/Impersonation/{userId}` | SuperAdmin    | Sets impersonated cookie with `impersonator_id` |
| POST   | `/api/Impersonation/exit`     | Any auth      | Restores SuperAdmin session from claim          |

---

## Middleware Pipeline Order

**File**: `src/backend/Api/Program.cs`

```
1.  Exception Handling           (catches all errors, first in pipeline)
2.  Forwarded Headers            (only when a proxy allowlist is configured)
3.  HSTS                         (production only — 365 days, includeSubDomains)
4.  Security Response Headers    (nosniff, frame-ancestors, referrer — static files too)
5.  Swagger/OpenAPI              (development only)
6.  Serilog Request Logging      (early for complete request logs)
7.  HTTPS Redirection
8.  Default Files + Static Files (short-circuit static file requests)
9.  CORS                         (between static files and auth)
10. Request Localization         (Accept-Language → CultureInfo, before auth for localized errors)
11. Authentication
11b. Data scope                  (DataScopeMiddleware: whose rows, from the principal just authenticated)
12. Identity Log Enrichment      (UserId/TenantId into the log — before the limiter, so a 429 names its caller)
13. Rate Limiter                 (after auth, so it can partition by user/tenant)
14. SubscriptionStatusMiddleware (after auth, before authz — checks subscription status)
15. Authorization
```

---

## Subscription Access Control

**File**: `src/backend/Api/Middleware/SubscriptionStatusMiddleware.cs`

| Status      | Access Level | Behavior                                 |
| ----------- | ------------ | ---------------------------------------- |
| `Active`    | Full         | All operations allowed                   |
| `Overdue`   | Full         | All operations + warning banner          |
| `Suspended` | ReadOnly     | GET/HEAD only — mutations return 403     |
| `Inactive`  | PaymentOnly  | 402 Payment Required — payment page only |

**Bypasses**: SuperAdmin (no TenantId), unauthenticated users, whitelisted paths (login, logout, profile, the password change, impersonation, subscription payment).

**Custom response headers** (on every authenticated+tenant response):

- `X-Subscription-Status` — Active | Overdue | Suspended | Inactive
- `X-Access-Level` — Full | ReadOnly | PaymentOnly
- `X-Days-Remaining` — integer (null on inactive)
- `X-Is-Trial` — boolean

---

## File Map

### Backend

```
backend/
├── Api/
│   ├── Program.cs                             Middleware order
│   ├── Endpoints/
│   │   ├── Users.cs                           Login, logout, profile, password change
│   │   └── Admin/
│   │       └── Impersonation.cs               Impersonate, exit impersonation
│   ├── Extensions/
│   │   ├── SecurityExtensions.cs              Authorization policies, HSTS
│   │   └── CorsExtensions.cs                  AllowCredentials, exposed headers
│   └── Middleware/
│       └── SubscriptionStatusMiddleware.cs     Access control by subscription status
└── Infrastructure/
    ├── Identity/
    │   ├── IdentityServiceExtensions.cs        Cookie config, SecurityStamp, password policy
    │   ├── ApplicationUser.cs                  IdentityUser<int> + custom properties
    │   ├── ApplicationUserClaimsPrincipalFactory.cs  Custom claims (tenant_id, etc.)
    │   └── LocalizedIdentityErrorDescriber.cs  Localized Identity errors via ILocalizer
    └── Authentication/
        ├── CurrentUser.cs                      ICurrentUser — reads HttpContext.User
        ├── ClaimsPrincipalExtensions.cs        Extension methods for claim extraction
        ├── UserManagerService.cs               IUserManager — wraps UserManager<T>
        └── AuthenticationServiceExtensions.cs  DI registration
```

### Frontend

```
src/angular/src/app/
├── core/
│   ├── auth/
│   │   ├── auth.service.ts                    Login, logout, initialize, cross-tab
│   │   ├── auth.interceptor.ts                401 handling (3 guards)
│   │   ├── auth.guard.ts                      Protected route guard
│   │   ├── guest.guard.ts                     Prevent auth users on login/register
│   │   ├── admin.guard.ts                     TenantAdmin guard
│   │   ├── super-admin.guard.ts               SuperAdmin guard
│   │   ├── impersonation.service.ts           Impersonate/exit (zero client state)
│   │   └── cross-tab-auth.channel.ts          BroadcastChannel transport
│   ├── interceptors/
│   │   ├── credentials.interceptor.ts         withCredentials: true
│   │   ├── loading.interceptor.ts             Global loading spinner
│   │   ├── subscription-status.interceptor.ts  Reads X-Subscription-* headers
│   │   └── error/
│   │       ├── error.interceptor.ts           Error routing
│   │       ├── api-error-handler-service.ts   Status code → action mapping
│   │       └── http-utils.ts                  Error parsing
│   ├── state/
│   │   ├── session.store.ts                   User, roles, isImpersonating
│   │   └── subscription.store.ts              Subscription status & banners
│   └── i18n/
│       └── language.interceptor.ts            Accept-Language header
├── features/auth/
│   ├── login/login.ts                         Login form component
│   └── register/register.ts                   Register then auto-login
└── app.config.ts                              Interceptor order, app initializers
```

---

## Security Summary

| Aspect                    | Decision                                      | Rationale                                                                        |
| ------------------------- | --------------------------------------------- | -------------------------------------------------------------------------------- |
| Auth type                 | HttpOnly cookie                               | Browser-native, XSS resistant — JavaScript cannot access                         |
| CSRF protection           | `SameSite=Lax` + no antiforgery               | `[FromBody]` JSON endpoints + `[FromForm]` endpoints use `.DisableAntiforgery()` |
| Session lifetime          | 7 days sliding                                | Active users never logout; inactive users must re-auth after 7 days              |
| Session revocation        | SecurityStamp check every 3 min               | Password/email/role changes take effect within 3 minutes                         |
| Cookie size               | < 3.5 KB                                      | Claims: UserId, TenantId, Roles, ImpersonatorId                                  |
| Impersonation cookie      | Session cookie (`IsPersistent=false`)         | Ends on browser close — prevents accidental persistent impersonation             |
| Impersonation exit        | Claim-based (`impersonator_id`)               | No backup cookie — no size/serialization/concurrency risks                       |
| Client-side token storage | **None**                                      | No localStorage, no sessionStorage, no memory tokens                             |
| Bearer scheme             | Registered, never issued                      | Sign-in defaults to the cookie; the composite's challenge is the anonymous 401   |
| HSTS                      | 365 days, includeSubDomains (production)      | Force HTTPS after first visit                                                    |

---

## Data Protection

The auth cookie is encrypted and signed with the Data Protection key ring. Nothing configures it —
there is no `AddDataProtection()` call anywhere — and that is fine on both targets: under IIS (prod)
the framework persists the key ring to an HKLM registry key ACLed to the app pool's worker account,
DPAPI-encrypted; on Azure App Service (the CI test site) to `%HOME%\ASP.NET\DataProtection-Keys`.
This is *not* the "keys held in memory, everyone logged out on restart" case — that only applies when
none of the framework's storage conditions match.

**Do not add `PersistKeysTo*` casually.** Specifying an explicit key repository is what makes the
framework deregister automatic key encryption at rest, so it would need an explicit
`ProtectKeysWith*` alongside it.

**The key ring is bound to the content root path**, because the application name is left at its
default. That is invisible until the path moves. Before a deploy to a versioned release folder, a
blue/green swap, or an IIS physical-path change, add:

```csharp
services.AddDataProtection().SetApplicationName("KuyumSmart");
```

Without it, that deploy silently invalidates every cookie and logs out every user, with no error
anywhere. Adding it is also a one-off logout of its own (it changes the discriminator the live
cookies were written under), so it belongs in the same planned deploy — not before one.

Separately: DPAPI keys are machine-bound. A second node or a move to another server needs an external
key ring (Azure Blob, Key Vault, Redis) regardless of the application name.

---

**Last Updated**: Temmuz 2026 | **.NET 10** · **Angular 22** · **Cookie-Based Auth**
