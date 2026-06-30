# Logout Mechanism — Review

**Last reviewed:** 2026-04-22
**Scope:** All logout paths across cookie-based auth (frontend + backend)

---

## TL;DR

- **Prod-ready.** Current complexity is required by cookie auth + cross-tab sync + concurrent-session takeover + impersonation + re-entrancy guards — not over-engineering.
- **Not verbose.** Frontend `logout()` is ~10 LOC, interceptor ~30 LOC, backend endpoint 3 LOC. Every line has a specific purpose.
- **No redundant triggers.** All six call sites are legitimate.
- **Nothing critical missing.** Admin "force logout" is covered implicitly via `SecurityStamp` rotation (password reset invalidates all sessions within 3 min).

---

## Full Logout Flow

```
user action / 401 / session takeover
        │
        ▼
 authService.logout()   ← single entry point
        │
        ├─ #loggingOut guard (re-entrancy)
        ├─ crossTab.broadcast({ type: 'LOGOUT' })
        ├─ sessionStore.clearSession()
        ├─ router.navigate(['/login'])
        └─ apiClient.logout()  ← fire-and-forget, catchError(EMPTY)
                │
                ▼
        POST /api/Users/logout (AllowAnonymous)
                │
                └─ SignInManager.SignOutAsync() → cookie cleared
```

---

## Who Calls `logout()`?

| # | Trigger | Location |
|---|---|---|
| 1 | User menu (AppShell) | [app-shell.ts:271](../src/angular/src/app/core/layout/app-shell.ts#L271) |
| 2 | Password change (force re-auth with new password) | [user-profile.ts:165](../src/angular/src/app/features/user-profile/user-profile.ts#L165) |
| 3 | `exitImpersonation()` error fallback (safety net) | [impersonation-manager.ts:66](../src/angular/src/app/core/auth/impersonation-manager.ts#L66) |
| 4 | 401 response (cookie expired) | [auth.interceptor.ts:48](../src/angular/src/app/core/auth/auth.interceptor.ts#L48) |
| 5 | Session takeover (`X-Session-Takeover` header) | [auth.interceptor.ts:44-48](../src/angular/src/app/core/auth/auth.interceptor.ts#L44-L48) |
| 6 | Remote LOGOUT broadcast from another tab — local cleanup only, no backend call | [auth-manager.ts:146](../src/angular/src/app/core/auth/auth-manager.ts#L146) |

---

## Guards — Why They Exist

These guards explain why "simple" logout needs two signals and a 30-line interceptor:

| Guard | Problem it solves |
|---|---|
| `#loggingOut` signal | N simultaneous 401s must collapse into a single logout (not N navigations/broadcasts/backend calls) |
| `#initializing` signal | A 401 during `APP_INITIALIZER` (no cookie yet) must not trigger logout — otherwise infinite `/login` redirect |
| `isIdentityEndpoint()` | 401 from the login form (bad credentials) must not trigger logout — user needs to see the error |
| `isApiRequest()` | 401 from a 3rd-party domain must not affect our session |
| Cross-tab LOGOUT re-entrancy check | Idempotency against duplicate broadcasts |

Every guard maps to a specific bug/UX issue. None is removable.

---

## Backend Logout Endpoint

[Users.cs:241-245](../src/backend/Api/Endpoints/Users.cs#L241-L245)

```csharp
anonGroup.MapPost(Logout, "logout");   // AllowAnonymous
private static async Task<Ok> Logout(SignInManager<ApplicationUser> signInManager)
{
    await signInManager.SignOutAsync();
    return TypedResults.Ok();
}
```

### Design decisions

- **`AllowAnonymous`** — intentional. A user with an expired/invalid cookie must still be able to POST logout and get 200 back. Otherwise the interceptor would 401 on logout itself, looping. `SignOutAsync()` on an anonymous request is a no-op beyond cookie deletion — harmless.
- **No dedicated CSRF token** — `SameSite=Lax` cookie + CORS origin validation is sufficient. Lax blocks cross-site POST.
- **Fire-and-forget** on the client — local state is cleared regardless of backend reachability. If backend is down, the cookie expires via 7-day sliding expiration.
- **Logout does not increment `SessionVersion`** — it only clears the current device's cookie. Other devices are unaffected. See [CONCURRENT-SESSION-LIMIT.md §Logout](CONCURRENT-SESSION-LIMIT.md#logout).

---

## Why Multiple Moving Parts?

Logout can't be a one-liner because it spans distinct concerns:

| Concern | Component |
|---|---|
| Clear HTTP cookie | Backend `SignOutAsync()` |
| Clear frontend state | `SessionStore.clearSession()` |
| Route redirect | `router.navigate(['/login'])` |
| Notify other tabs | `CrossTabAuthChannel.broadcast('LOGOUT')` |
| Collapse concurrent 401s | `#loggingOut` signal |
| Takeover UX | `X-Session-Takeover` header + toast |
| Distinguish login-form 401 from session-expiry 401 | `isIdentityEndpoint()` |

Each concern lives in its own file — Single Responsibility holds.

---

## Known Non-Critical Gaps

1. **No self-service "sign out everywhere."** Listed as future work in CONCURRENT-SESSION-LIMIT.md. Changing password achieves the same effect indirectly (SecurityStamp rotation invalidates all sessions within 3 min).
2. **No admin "force logout this user" button.** `POST /api/users/{id}/reset-password` implicitly covers this by rotating SecurityStamp.
3. **No login/logout audit log.** Future work for SOC2/GDPR compliance.

---

## Documentation Map

There was no single logout doc before — this file is that doc. Related details remain in their topical homes:

| File | Logout-relevant content |
|---|---|
| [COOKIE-AUTH-MIGRATION.md](COOKIE-AUTH-MIGRATION.md) | Cookie config, SecurityStamp revocation (3 min), sliding expiration |
| [CROSS-TAB-AUTH-SYNC.md](CROSS-TAB-AUTH-SYNC.md) | Source vs receiver tab logout semantics, `#loggingOut` guard, test scenarios |
| [CONCURRENT-SESSION-LIMIT.md](CONCURRENT-SESSION-LIMIT.md) | Session takeover flow, `X-Session-Takeover` header, rationale for not bumping SessionVersion on logout |
| [IMPERSONATION.md](IMPERSONATION.md) | Impersonation exit fallback to logout |

---

## Verdict

Keep the current mechanism as-is. Dead code (`Home.logout()` never called from template) has been removed in this cleanup pass.

Possible additions (not required for prod):

- Self-service "sign out from all devices" (bumps `SessionVersion`)
- `LoginAudit` table for compliance
