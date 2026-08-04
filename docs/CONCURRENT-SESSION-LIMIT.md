# Concurrent Session Limit — Reference

**Status:** Implemented (2026-04-22)
**Related docs:** [IMPERSONATION.md](IMPERSONATION.md), [CROSS-TAB-AUTH-SYNC.md](CROSS-TAB-AUTH-SYNC.md), [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md)

---

## Overview

KuyumSmart is sold on a **per-seat license** model. Without this feature, tenants could bypass the licensed `SeatCount` on their subscription by creating a single account and sharing the credentials across multiple staff members. This feature enforces the invariant:

> **One account = one active session at any moment.**

Strategy: **last-login-wins.** A second login on a new device atomically displaces the previous session. The displaced device is notified within ≤ 3 minutes (the `SecurityStampValidatorOptions.ValidationInterval`).

---

## Design: `SessionVersion` Claim

The chosen approach is a **monotonically incrementing `SessionVersion` column** on `AspNetUsers`. On every successful login the value is incremented by 1 and embedded in the auth cookie as the `"sv"` claim. On every `SecurityStamp` validation cycle the claim value in the cookie is compared to the DB column; a mismatch means a newer login has taken over the session.

This approach was chosen over alternatives (server-side `ITicketStore`, fingerprinting, SecurityStamp reuse) because:

- No server-side session storage — cookie remains self-contained (HMAC-signed).
- No distributed cache dependency — works correctly in multi-instance deployment.
- Zero impact on security tokens (password-reset, email-confirmation) — those are tied to `SecurityStamp`, which is not touched on login.
- Race-safe via atomic SQL `UPDATE … OUTPUT INSERTED / RETURNING`.

---

## Data Model

**File:** `src/backend/Infrastructure/Identity/ApplicationUser.cs`

```csharp
public long SessionVersion { get; set; }
```

EF Core migration `AddSessionVersionToApplicationUser` added the column:

```sql
ALTER TABLE AspNetUsers ADD SessionVersion BIGINT NOT NULL DEFAULT 0;
```

Existing users start at `0`. Their `SessionVersion` is incremented on their next login.

---

## Request / Response Flow

```
Device A — Login
  → IncrementSessionVersionAsync(userId) → DB.SessionVersion = 1
  → SignInAsync  → cookie["sv"] = 1

Device A — Subsequent requests
  → (within ValidationInterval: principal accepted as-is, no DB round-trip)
  → (interval elapsed) → VerifySecurityStamp → DB.SessionVersion == 1 == cookie["sv"] → OK

Device B — Login (same credentials)
  → IncrementSessionVersionAsync(userId) → DB.SessionVersion = 2
  → SignInAsync  → cookie["sv"] = 2

Device A — Next request after ValidationInterval elapses
  → VerifySecurityStamp → DB.SessionVersion == 2 ≠ cookie["sv"] == 1
  → Response header: X-Session-Takeover: true
  → Principal rejected → 401
  → Angular interceptor: toast("auth.sessionTakenOver") → logout()
```

---

## Backend Implementation

### 1. Claim constant and helper

**File:** `src/backend/Infrastructure/Authentication/ClaimsPrincipalExtensions.cs`

```csharp
public const string SessionVersionClaimType = "sv";

// C# 14 extension block
extension(ClaimsPrincipal user)
{
    public long? GetSessionVersion()
    {
        var claim = user.FindFirstValue(SessionVersionClaimType);
        return claim is not null && long.TryParse(claim, out var v) ? v : null;
    }
}
```

### 2. Embedding the claim in the cookie

**File:** `src/backend/Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs`

`GenerateClaimsAsync` override adds the claim to every principal:

```csharp
identity.AddClaim(new Claim(
    ClaimsPrincipalExtensions.SessionVersionClaimType,
    user.SessionVersion.ToString(CultureInfo.InvariantCulture)
));
```

Because `SignInAsync` calls this factory, the cookie always carries the value that was written immediately before the `SignInAsync` call. The order is intentional: **increment first, then sign in** — see §Login Flow.

### 3. Login flow (atomic increment)

**File:** `src/backend/Infrastructure/Authentication/UserManagerService.cs` → `LoginAsync`

```
1. FindByEmailAsync(email)
   — if not found: dummy PBKDF2 verify to equalize timing (prevents user enumeration)
   — return InvalidCredentials

2. CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)
   — respects Identity lockout policy (5 attempts / 5 min lockout)
   — does NOT set the auth cookie

3. IncrementSessionVersionAsync(userId)
   — atomically increments and returns the new value (see §Atomic Increment)
   — assigns user.SessionVersion = returnedValue

4. SignInAsync(user, isPersistent: true)
   — ClaimsPrincipalFactory reads user.SessionVersion (now updated) → "sv" claim in cookie
```

**Timing equalization (user enumeration protection):**

```csharp
if (user is null)
{
    // A missing account returns in ~1ms (DB lookup only).
    // A bad password takes ~100ms (PBKDF2 hash work).
    // Performing a dummy verify equalizes both paths.
    userManager.PasswordHasher.VerifyHashedPassword(new ApplicationUser(), _dummyPasswordHash, password);
    return Result.Failure(UserErrors.InvalidCredentials);
}
```

`_dummyPasswordHash` is pre-computed once during DI construction from the same `IPasswordHasher<TUser>` instance, matching the configured `PasswordHasherOptions.IterationCount`.

### 4. Atomic increment — `ApplicationDbContext.IncrementSessionVersionAsync`

**File:** `src/backend/Infrastructure/Data/ApplicationDbContextExtensions.cs`

Prevents the race window where two concurrent logins could both receive the same `sv` value:

```
Without atomic return:
  T0: Login A → UPDATE → DB=6.  T1: Login B → UPDATE → DB=7.
  A reloads → sees 7. B reloads → sees 7. Both cookies get sv=7 — both survive.

With atomic return (OUTPUT INSERTED / RETURNING):
  A gets 6 returned.  B gets 7 returned.  Each cookie gets a unique sv.
```

SQL Server branch:

```sql
UPDATE AspNetUsers SET SessionVersion = SessionVersion + 1
OUTPUT INSERTED.SessionVersion
WHERE Id = @userId
```

PostgreSQL branch:

```sql
UPDATE "AspNetUsers" SET "SessionVersion" = "SessionVersion" + 1
WHERE "Id" = @userId
RETURNING "SessionVersion"
```

Both branches throw `InvalidOperationException` if the UPDATE matches no row (concurrent delete scenario).

### 5. Blocking the old `MapIdentityApi` login endpoint

**File:** `src/backend/Api/Endpoints/Users.cs`

The endpoint registered by `MapIdentityApi` at `POST /identity/login` does not increment `SessionVersion`. It is blocked with an `AddEndpointFilter` that returns **410 Gone**:

```csharp
if (path?.EndsWith("/login", StringComparison.OrdinalIgnoreCase) == true)
    return Results.Problem(title: "Endpoint Disabled",
                           detail: "Use POST /api/Users/login instead.",
                           statusCode: StatusCodes.Status410Gone);
```

The custom endpoint is at `POST /api/Users/login` (anonymous, rate-limited).

### 6. Session validation — `SessionVersionStampValidator`

**File:** `src/backend/Infrastructure/Identity/SessionVersionStampValidator.cs`

Subclass of `SecurityStampValidator<ApplicationUser>`. Overrides `VerifySecurityStamp`:

```
1. base.VerifySecurityStamp(principal)
   — validates SecurityStamp as usual
   — returns null (reject) on stamp mismatch or user not found

2. Impersonation bypass:
   — if impersonator_id claim is present → return user (skip version check)
   — rationale: SuperAdmin does not control the target user's SessionVersion;
     if the target logs in from their own device the version increments, which
     must not invalidate the impersonation session.

3. SessionVersion check:
   — cookieSv = principal.GetSessionVersion()
   — if null → pre-feature cookie (no "sv" claim) → reject silently (no takeover header)
   — if user.SessionVersion != cookieSv → set X-Session-Takeover: true → reject
   — otherwise → return user (session valid)
```

Registration in `IdentityServiceExtensions.cs`:

```csharp
services.Replace(ServiceDescriptor.Scoped<ISecurityStampValidator, SessionVersionStampValidator>());
```

### 7. Validation interval

**File:** `src/backend/Infrastructure/Identity/IdentityServiceExtensions.cs`

```csharp
options.ValidationInterval = TimeSpan.FromMinutes(3);
```

The default ASP.NET Core value is 30 minutes. 3 minutes was chosen as the balance between:

- **UX:** displaced session is detected within ≤ 3 minutes.
- **DB load:** single PK `SELECT` per active user per 3 minutes — negligible at current B2B scale.

`ValidationInterval` is **not** per-request; it is a per-user sliding window. Only when the interval has elapsed since the last stamp check does the next request trigger a DB round-trip.

---

## Frontend Implementation

### Auth interceptor

**File:** `src/angular/src/app/core/auth/auth.interceptor.ts`

On a 401 response from any non-identity endpoint:

```typescript
if (error.headers.get("X-Session-Takeover") === "true") {
  toast.warn(t("auth.sessionTakenOver"));
}
authService.logout();
```

The `isCredentialEndpoint()` guard (`@core/constants`, shared with `ApiErrorHandler`) covers `/api/Users/identity/*`, `/api/Users/login` and `/api/Users/register` so that credential errors from the login form are not misinterpreted as session expiry and do not trigger automatic logout.

### Auth manager login call

**File:** `src/angular/src/app/core/auth/auth-manager.ts`

Uses the generated `UsersService` (Orval) to call the custom endpoint. Login is a command, so it is
awaited rather than exposed as a resource:

```typescript
async login(request: LoginCommand): Promise<UserProfileDto> {
  try {
    await lastValueFrom(this.apiClient.loginUser(request));
    const profile = await lastValueFrom(this.fetchCurrentUserProfile());
    this.crossTab.broadcast({ type: 'LOGIN' });
    return profile;
  } finally {
    // Released on success and on failure alike.
    this.#loggingOut.set(false);
  }
}
```

---

## Localization Keys

| File                                 | Key                           | Value (en)                                                        |
| ------------------------------------ | ----------------------------- | ----------------------------------------------------------------- |
| `AppTranslations.{tr,en,de}.json`    | `Auth.Login.SessionTakenOver` | User-facing takeover message (localized per language)             |
| `{tr-TR,en-US,de-DE}.json` (Angular) | `auth.sessionTakenOver`       | Same message, shown as a warning toast before the logout redirect |

---

## Edge Cases

### Password / email change

`UserManager` updates `SecurityStamp` on these operations. The changed stamp causes the existing cookie to be rejected on the next validation cycle independent of `SessionVersion`. The two mechanisms do not interfere.

### Impersonation sessions

SuperAdmin impersonation cookies carry `impersonator_id`. `SessionVersionStampValidator` skips the version check for these cookies. Impersonation cookies are `IsPersistent=false` (session scope) and expire when the browser closes.

### Race condition: two concurrent logins

Handled by `dbContext.IncrementSessionVersionAsync(...)` extension method (Infrastructure/Data/ApplicationDbContextExtensions.cs). The `UPDATE … OUTPUT INSERTED` / `RETURNING` syntax is row-level atomic; two concurrent logins receive distinct `sv` values. The one with the lower value will be displaced on its next validation cycle.

### Pre-feature cookies (deploy migration)

Sessions issued before `SessionVersion` was deployed do not carry the `"sv"` claim. `GetSessionVersion()` returns `null`. `SessionVersionStampValidator` rejects these silently (no `X-Session-Takeover` header) — the user sees an ordinary session expiry and must re-authenticate.

### Logout

`SessionVersion` is **not incremented on logout.** Logout only deletes the current device's cookie. If the user is logged in on another device, that session is not affected. "Sign out everywhere" is a future feature (see §Future Extensions).

---

## Files Changed

| File                                                                       | Change                                                           |
| -------------------------------------------------------------------------- | ---------------------------------------------------------------- |
| `src/backend/Infrastructure/Identity/ApplicationUser.cs`                       | Added `SessionVersion` property                                  |
| `src/backend/Infrastructure/Data/ApplicationDbContextExtensions.cs`            | Extension method: provider-aware atomic SessionVersion increment |
| `src/backend/Infrastructure/Authentication/ClaimsPrincipalExtensions.cs`       | Added `SessionVersionClaimType`, `GetSessionVersion()`           |
| `src/backend/Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs` | Embeds `"sv"` claim in every principal                           |
| `src/backend/Infrastructure/Authentication/UserManagerService.cs`              | `LoginAsync` — atomic increment + timing equalization            |
| `src/backend/Infrastructure/Identity/SessionVersionStampValidator.cs`          | New class — overrides stamp validation with version check        |
| `src/backend/Infrastructure/Identity/IdentityServiceExtensions.cs`             | Replaces default validator; sets `ValidationInterval = 3 min`    |
| `src/backend/Api/Endpoints/Users.cs`                                           | Blocks `POST /identity/login` with 410 Gone                      |
| `src/angular/src/app/core/auth/auth.interceptor.ts`                            | Handles `X-Session-Takeover` header, shows takeover toast        |
| `src/angular/src/app/core/auth/auth-manager.ts`                                | Uses the generated `UsersService` for login                      |
| `src/backend/Infrastructure/Data/Migrations/`                                  | `AddSessionVersionToApplicationUser`                             |
| 6 × localization files                                                     | `Auth.Login.SessionTakenOver` / `auth.sessionTakenOver`          |

---

## Future Extensions

The current implementation is intentionally minimal (one active session per user, no admin visibility). The same infrastructure supports:

1. **N > 1 concurrent sessions per user** — replace `SessionVersion` with a `UserSession` table (UserId, SessionId, DeviceLabel, CreatedAt). Add plan-level `MaxConcurrentSessionsPerUser` config.
2. **"Active sessions" admin panel** — fed from the `UserSession` table; one-click force-logout per device.
3. **"Sign out from all devices" self-service** — user triggers `SessionVersion += 1` from their own profile page.
4. **Login audit log** — `LoginAudit` table (userId, IP, User-Agent, timestamp). Required for SOC2/GDPR compliance.
5. **Kiosk account exemption** — `ApplicationUser.IsKioskAccount = true` flag; `SessionVersionStampValidator` skips the check for these accounts.
6. **Per-tenant session policy** — `Tenant.MaxConcurrentSessionsPerUser` config for tenants that need multi-device flexibility.
