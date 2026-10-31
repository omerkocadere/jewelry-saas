# SuperAdmin Impersonation

SuperAdmin users can temporarily assume any tenant user's identity to see the application exactly as that user does — same roles, permissions, tenant data, and UI. The entire session lifecycle is managed server-side via cookie claims; the frontend stores no tokens, no sessionStorage, and no impersonation-specific client state.

---

## Table of Contents

- [Design Decisions](#design-decisions)
- [Session Lifecycle](#session-lifecycle)
- [Backend](#backend)
  - [File Map](#file-map)
  - [Starting an Impersonation](#starting-an-impersonation)
  - [Cookie Creation](#cookie-creation)
  - [Exiting an Impersonation](#exiting-an-impersonation)
  - [Restoring the SuperAdmin Session](#restoring-the-superadmin-session)
  - [SecurityStamp Claim Preservation](#securitystamp-claim-preservation)
  - [User Profile Enrichment](#user-profile-enrichment)
  - [Tenant Isolation During Impersonation](#tenant-isolation-during-impersonation)
  - [Endpoint Authorization](#endpoint-authorization)
  - [Domain Errors](#domain-errors)
- [Frontend](#frontend)
  - [ImpersonationManager](#impersonationmanager)
  - [SessionStore](#sessionstore)
  - [Login As UI](#login-as-ui)
  - [Impersonation Banner](#impersonation-banner)
  - [Cross-Tab Synchronization](#cross-tab-synchronization)
- [Security Model](#security-model)
- [API Reference](#api-reference)

---

## Design Decisions

### Why full user impersonation instead of tenant switching?

A simple `X-Tenant-Id` header approach only switches the tenant context — the active user's roles, permissions, and user-specific data remain those of the SuperAdmin. In real support scenarios, the SuperAdmin needs to see things exactly as that user does: the difference between TenantAdmin and StoreStaff roles, user-specific settings, and the complete UI experience.

### Why a cookie claim instead of a separate impersonation token?

| Concern              | Cookie Claim Approach                                                                      |
| -------------------- | ------------------------------------------------------------------------------------------ |
| **XSS resistance**   | `impersonator_id` is embedded in an HttpOnly cookie — JavaScript cannot access it          |
| **State management** | No sessionStorage, no localStorage, no client-side duplication                             |
| **Session expiry**   | `IsPersistent = false` — impersonation ends when the browser closes                        |
| **Exit mechanism**   | Server-side only — the frontend does not need to know how to restore the previous session  |
| **Page refresh**     | `AuthManager.initialize()` re-fetches the profile → all state is restored from the backend |

---

## Session Lifecycle

```
SuperAdmin                  Frontend                    Backend
    │                           │                           │
    │── Click "Login As" ──────►│                           │
    │                           │── POST /api/Impersonation/{userId} ──►│
    │                           │                           │ Validate target user
    │                           │                           │ Build ClaimsPrincipal
    │                           │                           │ Inject impersonator_id claim
    │                           │                           │ SignInAsync (session cookie)
    │                           │◄── 204 + Set-Cookie ──────│
    │                           │                           │
    │                           │── GET /api/Users/profile ──►│
    │                           │◄── UserProfileDto (isImpersonating=true) ──│
    │                           │                           │
    │◄── BroadcastChannel sync ─│ (other tabs updated)      │
    │                           │                           │
    │── Click "Exit" ──────────►│                           │
    │                           │── POST /api/Impersonation/exit ──►│
    │                           │                           │ Read impersonator_id claim
    │                           │                           │ Fetch SuperAdmin (IdentityDirectory)
    │                           │                           │ SignInAsync (persistent cookie)
    │                           │◄── 204 + Set-Cookie ──────│
    │                           │── GET /api/Users/profile ──►│
    │                           │◄── UserProfileDto (isImpersonating=false) ──│
    │                           │                           │
    │                           │── navigate /platform/tenants ──►│
```

### State at each phase

| Phase                     | `ICurrentUser.TenantId` | `ICurrentUser.ImpersonatorId` | Cookie Persistence       |
| ------------------------- | ----------------------- | ----------------------------- | ------------------------ |
| Normal SuperAdmin session | `null`                  | `null`                        | Persistent               |
| During impersonation      | Target user's tenant ID | SuperAdmin's user ID          | Session (non-persistent) |
| After exit                | `null`                  | `null`                        | Persistent (restored)    |

---

## Backend

### File Map

```
Domain/
  Users/
    ImpersonationErrors.cs                — Static readonly error definitions

Application/
  Admin/
    Impersonate/
      ImpersonateUserCommand.cs           — Start command + handler (same file)
      ImpersonateUserCommandValidator.cs  — FluentValidation rules
      ExitImpersonationCommand.cs         — Exit command + handler (same file)
  Users/
    GetProfile/
      GetUserProfileQuery.cs              — Populates IsImpersonating and ImpersonatorName

Infrastructure/
  Authentication/
    ClaimsPrincipalExtensions.cs          — Claim type constants + C# 14 extension members
    CurrentUser.cs                        — ICurrentUser implementation (reads ImpersonatorId)
    UserAuthService.cs                    — SignInAsImpersonatedUserAsync, SignInWithIdAsync
  Identity/
    IdentityDirectory.cs                  — The platform account behind an impersonation, and its name
    IdentityServiceExtensions.cs          — OnRefreshingPrincipal callback

Api/
  Endpoints/
    Admin/
      Impersonation.cs                    — POST /{userId} and POST /exit

Frontend/
  core/
    auth/
      impersonation-manager.ts            — Impersonate / exit API calls + navigation
    state/
      session.store.ts                    — isImpersonating computed signal
    layout/
      app-shell.ts / app-shell.html       — Impersonation warning banner (topbar + sidebar)
  features/
    admin/user-management/                — "Login As" button (tenant scope)
    platform/users/                       — "Login As" button (platform scope)
```

### Starting an Impersonation

`ImpersonateUserCommand` handler validates business rules in this exact order:

```csharp
public record ImpersonateUserCommand(int UserId) : ICommand;
```

| Step | Check                                       | Error on failure                          |
| ---- | ------------------------------------------- | ----------------------------------------- |
| 1    | `currentUser.IsSuperAdmin`                  | `Impersonation.Auth.NotSuperAdmin` (403)  |
| 2    | `userManager.FindByIdAsync(request.UserId)` | `Impersonation.Target.NotFound` (404)     |
| 3    | Target's roles contain `SuperAdmin`?        | `Impersonation.Target.IsSuperAdmin` (403) |
| 4    | `targetUser.TenantId is null`?              | `Impersonation.Target.NoTenant` (403)     |
| 5    | `currentUser.UserId` is null?               | `Impersonation.Auth.NotSuperAdmin` (403)  |

> **Note on soft-deleted users:** Step 2 runs in the SuperAdmin's platform scope, so `IUserManager.FindByIdAsync()` reads the accounts across tenants (`WithinScope()`), and it goes through EF Core and respects the global `SoftDelete` filter. Soft-deleted users are automatically excluded — the handler never sees them and returns `Target.NotFound`.

After all checks pass, `IUserManager.SignInAsImpersonatedUserAsync(targetUserId, currentAdminId)` is called.

A separate `ImpersonateUserCommandValidator` runs before the handler via the `ValidationBehaviour` pipeline:

```csharp
public sealed class ImpersonateUserCommandValidator : AbstractValidator<ImpersonateUserCommand>
{
    public ImpersonateUserCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.UserId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.User.Id.Invalid"])
            .WithName(localizer["PropertyName.UserId"]);
    }
}
```

### Cookie Creation

`SignInAsImpersonatedUserAsync` in `UserAuthService` reads the target across tenants (soft delete kept, so a deleted
user cannot be impersonated), builds the target's full principal with the claims factory (roles, security stamp,
`tenant_id`), adds `impersonator_id`, and writes a session cookie (`IsPersistent = false`: it ends with the browser).

The `impersonator_id` claim is **never produced** by `ApplicationUserClaimsPrincipalFactory`. It is not a stored entity property — it exists only in the cookie for the duration of the impersonation session. This is intentional: the factory builds claims from the user entity, and `impersonator_id` is a session-level concept that does not belong on the user.

### Exiting an Impersonation

`ExitImpersonationCommand` handler:

```csharp
public record ExitImpersonationCommand : ICommand;
```

The handler reads `ICurrentUser.ImpersonatorId`. If absent, returns `Impersonation.Exit.NotImpersonating` (409). If present, calls `userAuth.SignInWithIdAsync(impersonatorId, isPersistent: true)` (`IUserAuthService`) to restore the SuperAdmin's persistent session.

### Restoring the SuperAdmin Session

`SignInWithIdAsync` in `UserAuthService`. The exit request runs in the impersonated tenant's scope, where the
SuperAdmin, who belongs to no tenant, is no row. So it finds the account through
`IdentityDirectory.FindPlatformUserAsync`, a platform lookup in a scope of its own that keeps the `SoftDelete`
filter (a deleted admin cannot be restored), and bumps its session version there
(`IdentityDirectory.IncrementSessionVersionAsync`).

After finding the SuperAdmin, `signInManager.SignInAsync(user, isPersistent: true)` writes a new persistent cookie without the `impersonator_id` claim, completing the exit.

### SecurityStamp Claim Preservation

ASP.NET Core's `SecurityStampValidator` re-validates the cookie periodically (configured to 3 minutes). During re-validation, it rebuilds the `ClaimsPrincipal` via `ApplicationUserClaimsPrincipalFactory` — which does **not** produce `impersonator_id` (it's runtime-only). Without intervention, the claim silently disappears after the first re-validation, breaking impersonation detection.

The `OnRefreshingPrincipal` callback in `IdentityServiceExtensions.cs` prevents this:

```csharp
options.ValidationInterval = TimeSpan.FromMinutes(3);

options.OnRefreshingPrincipal = context =>
{
    var impersonatorClaim = context.CurrentPrincipal?
        .FindFirst(ClaimsPrincipalExtensions.ImpersonatorIdClaimType);

    if (impersonatorClaim is not null && context.NewPrincipal?.Identity is ClaimsIdentity identity)
        identity.AddClaim(new Claim(impersonatorClaim.Type, impersonatorClaim.Value));

    return Task.CompletedTask;
};
```

This copies the `impersonator_id` claim from the old principal to the new one during every stamp refresh, keeping the impersonation session intact for its entire lifetime.

### User Profile Enrichment

`GetUserProfileQuery` sets `IsImpersonating` from the claim, and `ImpersonatorName` through
`IIdentityDirectory.GetPlatformUserDisplayNameAsync`. The request is the impersonated tenant's and the SuperAdmin is
no row of it, so the directory reads the name in a platform scope of its own, and only for a platform account (no
tenant): a tenant user's id gives no name, a safety layer beyond the `impersonator_id` claim itself.

### Tenant Isolation During Impersonation

`ICurrentUser` reads the `ClaimsPrincipal` via `IHttpContextAccessor`. During impersonation, the principal belongs to the impersonated user:

```
Normal session:       ICurrentUser.TenantId = null,              ImpersonatorId = null
Impersonation:        ICurrentUser.TenantId = <target_tenant>,   ImpersonatorId = <superadmin_id>
```

`DataScopeMiddleware` sets the request's data scope from that principal, and the tenant filter reads by the scope
([TENANT-ISOLATION.md](../platform/TENANT-ISOLATION.md)):

- **Normal SuperAdmin session:** the platform scope → no tenant's rows, except where a handler reads `AcrossTenants()`
- **During impersonation:** the target's tenant claim → `Tenant(<target_tenant>)` → only the target tenant's data is visible

All Application layer query handlers automatically scope to the impersonated tenant's data without any impersonation-specific logic.

### What an Impersonated Session May Not Do

The session acts as the user, but an act the record would attribute to the user as their own is refused while
`ICurrentUser.ImpersonatorId` is set, in the handler:

- **The password change** (`ChangePasswordCommand` → `User.Password.ImpersonatedChange`, 403), even with the right
  current password. The password is the user's secret. Inside the impersonated session the user's own row offers no
  reset either, so support leaves the impersonation, then resets it from the platform user list. A direct call spends the
  SuperAdmin's own password-change budget, not the user's (`RATE-LIMITING.md`).
- **The price screens' currency consent** (`UpdatePriceScreenCurrenciesCommand` → `PriceScreen.Currencies.ImpersonatedConsent`):
  the record would name the owner as having accepted the legal notice.

A new act of that kind follows the same pattern.

### Endpoint Authorization

| Endpoint                           | Policy                   | Reason                                                                                                                                                                          |
| ---------------------------------- | ------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `POST /api/Impersonation/{userId}` | `SuperAdminPolicy`       | Only SuperAdmin can initiate                                                                                                                                                    |
| `POST /api/Impersonation/exit`     | `RequireAuthorization()` | During impersonation, the active identity is the impersonated user (no SuperAdmin role). Authorization is enforced inside the handler by checking `ICurrentUser.ImpersonatorId` |

### Domain Errors

All errors are defined as `static readonly` in `ImpersonationErrors.cs`:

| Code                                     | Type       | Used By                                                                               |
| ---------------------------------------- | ---------- | ------------------------------------------------------------------------------------- |
| `Impersonation.Auth.NotSuperAdmin`       | Forbidden  | `ImpersonateUserCommandHandler`                                                       |
| `Impersonation.Target.IsSuperAdmin`      | Forbidden  | `ImpersonateUserCommandHandler`                                                       |
| `Impersonation.Target.NotFound`          | NotFound   | `ImpersonateUserCommandHandler`, `SignInAsImpersonatedUserAsync`, `SignInWithIdAsync` |
| `Impersonation.Target.NoTenant`          | Forbidden  | `ImpersonateUserCommandHandler`                                                       |
| `Impersonation.Exit.NotImpersonating`    | Conflict   | `ExitImpersonationCommandHandler`                                                     |
| `Impersonation.Principal.CreationFailed` | Problem    | `SignInAsImpersonatedUserAsync`                                                       |

---

## Frontend

### ImpersonationManager

`core/auth/impersonation-manager.ts` — `@Service()` singleton. Uses the generated `ImpersonationService` (Orval) for API calls. No client-side state.

```typescript
@Service()
export class ImpersonationManager {
  private readonly apiClient = inject(ImpersonationService);
  private readonly auth = inject(AuthManager);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);

  readonly isImpersonating = this.sessionStore.isImpersonating;

  impersonate(userId: number): Observable<void> {
    return this.apiClient.impersonateUser(userId).pipe(
      switchMap(() => this.auth.fetchCurrentUserProfile()),
      tap(() => {
        this.auth.broadcastSessionUpdate();
        this.router.navigate(["/"]);
      }),
      map(() => void 0),
    );
  }

  exitImpersonation(): void {
    this.apiClient
      .exitImpersonation()
      .pipe(switchMap(() => this.auth.fetchCurrentUserProfile()))
      .subscribe({
        next: () => {
          this.auth.broadcastSessionUpdate();
          this.router.navigate(["/platform/tenants"]);
        },
        error: () => this.auth.logout(),
      });
  }
}
```

Both methods follow the same pattern:

1. **API call** → server replaces the cookie
2. **`fetchCurrentUserProfile()`** → `SessionStore` is updated with the new identity
3. **`broadcastSessionUpdate()`** → other tabs are synchronized via `BroadcastChannel`
4. **Router navigate** → `impersonate` goes to `/`, `exit` goes to `/platform/tenants`

`exitImpersonation` calls `auth.logout()` on error to clear an inconsistent session (e.g., cookie was replaced but profile fetch failed).

### SessionStore

`core/state/session.store.ts` — `isImpersonating` is a `computed` signal derived from the user profile:

```typescript
readonly isImpersonating = computed(() => this.#user()?.isImpersonating ?? false);
```

No client-side state is stored for impersonation. On page reload, `AuthManager.initialize()` re-fetches the profile from the backend, and all impersonation state is naturally restored.

Roles are not stored separately — `#roles` is `computed(() => this.#user()?.roles ?? [])`. When the cookie is swapped during impersonation and `fetchCurrentUserProfile()` writes the new profile, the roles of the previous identity cannot survive: there is no second copy to go stale. The same holds for `storeId` and `enabledModules`, which are also derived from `#user`.

**Backend `UserProfileDto` exposes two impersonation fields:**

| Field              | Type             | Description                                                 |
| ------------------ | ---------------- | ----------------------------------------------------------- |
| `isImpersonating`  | `boolean`        | `true` when `ImpersonatorId` claim is present in the cookie |
| `impersonatorName` | `string \| null` | SuperAdmin's full name; `null` during normal sessions       |

### Login As UI

The "Login As" button appears in two locations:

**1. Tenant User Management** (`features/admin/user-management/`) — visible when `sessionStore.isSuperAdmin()`:

```html
@if (sessionStore.isSuperAdmin()) {
<p-button
  icon="pi pi-sign-in"
  [rounded]="true"
  [text]="true"
  severity="success"
  (onClick)="loginAs(user)"
  pTooltip="{{ t('users.loginAs') }}"
/>
}
```

**2. Platform User Management** (`features/platform/users/`) — visible for non-SuperAdmin target users:

```html
@if (!user.isSuperAdmin) {
<p-button
  icon="pi pi-sign-in"
  variant="text"
  [raised]="true"
  size="small"
  severity="success"
  (onClick)="loginAs(user)"
  [ariaLabel]="t('users.loginAs')"
  pTooltip="{{ t('users.loginAs') }}"
  tooltipPosition="bottom"
/>
}
```

Both call `impersonationService.impersonate(user.id)` and show success/error messages via `MessageHelper`.

### Impersonation Banner

A persistent warning banner is rendered in the `AppShellComponent` (`core/layout/app-shell`) during impersonation sessions. It appears in two layout variants:

**Topbar mode** (default) — centered in the top navigation bar:

```html
@if (impersonationService.isImpersonating()) {
<div class="flex items-center gap-2.5 bg-orange-50 border border-orange-200 rounded-xl px-3 py-1.5 shadow-sm">
  <i class="pi pi-eye text-orange-600"></i>
  <span>{{ t('app.viewingAsTenant', { tenantName: currentUser?.tenantName }) }}</span>
  @if (impersonatorName(); as name) {
  <span>{{ t('app.impersonatedBy', { name }) }}</span>
  }
  <p-button icon="pi pi-sign-out" severity="warn" variant="text" (onClick)="exitImpersonation()" />
</div>
}
```

**Compact sidebar mode** (when topbar is hidden) — rendered in the sidebar footer with a collapsible variant that shows only the eye icon when the sidebar is collapsed.

The banner:

- Shows the tenant name being viewed (`app.viewingAsTenant`)
- Shows the SuperAdmin's name who initiated impersonation (`app.impersonatedBy`)
- Provides a one-click "Exit" button that calls `impersonationService.exitImpersonation()`
- Is driven entirely by `SessionStore` signals — no additional client state
- Uses orange theming (`bg-orange-50`, `border-orange-200`) to distinguish from normal UI

### Cross-Tab Synchronization

Both impersonation start and exit publish a `SESSION_UPDATED` message via `broadcastSessionUpdate()`. Other browser tabs receive this message and call `fetchCurrentUserProfile()` to update their own `SessionStore`. See [CROSS-TAB-AUTH-SYNC.md](./CROSS-TAB-AUTH-SYNC.md) for details.

---

## Security Model

### Cookie Properties

| Property         | Value                                   | Purpose                                                          |
| ---------------- | --------------------------------------- | ---------------------------------------------------------------- |
| **HttpOnly**     | `true`                                  | JavaScript cannot access the `impersonator_id` claim             |
| **Secure**       | `true` (production)                     | Transmitted over HTTPS only                                      |
| **IsPersistent** | `false` (impersonation) / `true` (exit) | Impersonation ends on browser close; SuperAdmin session survives |
| **SameSite**     | Configured                              | CSRF protection                                                  |

### Tenant Isolation

During impersonation, all Application query handlers automatically scope to the target tenant's data via the global EF Core tenant filter. Without impersonation, a SuperAdmin's request runs in the platform scope and reads another tenant's rows only where a handler says `AcrossTenants()`. Impersonation narrows it further: the SuperAdmin sees only what the impersonated user sees.

### Restrictions

- Only SuperAdmin can start an impersonation session
- SuperAdmin cannot impersonate another SuperAdmin
- Users without a tenant cannot be impersonated
- Soft-deleted users are invisible (EF Core filter) — impersonation against them returns 404
- Exit endpoint uses `RequireAuthorization()` without the SuperAdmin role — because the active identity during impersonation is the impersonated user, not the SuperAdmin

### Audit

There is currently no structured audit log. The `ImpersonateUserCommand` and `ExitImpersonationCommand` handlers are automatically logged by `LoggingBehaviour` (Application pipeline).

---

## API Reference

### `POST /api/Impersonation/{userId}`

**Authorization:** `SuperAdminPolicy`

**Success:** `204 No Content` + `Set-Cookie` header (new impersonation session cookie)

| HTTP | Condition                                                    |
| ---- | ------------------------------------------------------------ |
| 400  | `userId ≤ 0` (FluentValidation)                              |
| 403  | Caller is not SuperAdmin, target is a SuperAdmin, or target has no tenant |
| 404  | Target user not found (including soft-deleted users)         |

### `POST /api/Impersonation/exit`

**Authorization:** `RequireAuthorization()` (impersonated identity is sufficient)

**Success:** `204 No Content` + `Set-Cookie` header (SuperAdmin persistent session restored)

> **Note:** The endpoint's OpenAPI metadata and handler both return `204 No Content`.

| HTTP | Condition                                         |
| ---- | ------------------------------------------------- |
| 409  | No `impersonator_id` claim in the current session |
| 404  | Original SuperAdmin not found (edge case)         |
