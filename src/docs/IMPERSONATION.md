# SuperAdmin "Login As" Impersonation Feature

**Branch:** `feature/superadmin-impersonation` → merged; cookie auth refactored in `cookie` branch (PR #92)
**Description:** Enable SuperAdmin users to impersonate tenant users for support and debugging purposes
**Status:** ✅ COMPLETED (Feb 2026: Refactored to cookie-based auth — no bearer tokens)

## Goal

Allow SuperAdmin users to temporarily "Login As" any tenant user, experiencing the system exactly as that user would. This is critical for customer support scenarios where SuperAdmin needs to troubleshoot issues or verify user experiences.

## Implementation Summary

### Backend Changes

1. **ImpersonationErrors.cs** - Domain error definitions
2. **ClaimsPrincipalExtensions** - Added `impersonator_id` claim type and helpers
3. **ImpersonateUserCommand** - CQRS command for impersonation (uses `SignInManager.SignInAsync`)
4. **ExitImpersonationCommand** - CQRS command for exit (re-signs SuperAdmin via `IgnoreQueryFilters`)
5. **Impersonation.cs** - API endpoints `POST /api/admin/impersonate/{userId}` and `POST /api/admin/exit-impersonation`

### Frontend Changes

1. **ImpersonationService** - Calls impersonate/exit API; server manages cookie
2. **ImpersonationBannerComponent** - Yellow warning banner with tenant/user info
3. **App integration** - Banner added to root component
4. **UserManagement** - "Login As" button for SuperAdmin

## How It Works

1. SuperAdmin clicks "Login As" button on a user in UserManagement
2. Frontend calls `POST /api/admin/impersonate/{userId}`
3. Backend validates SuperAdmin, calls `SignInManager.SignInAsync` for the target user with an extra `ImpersonatorId` claim (original SuperAdmin's id) — this overwrites the auth cookie
4. Frontend calls `/api/Users/identity/me` to refresh session state; `SessionStore` detects `impersonatorId` claim → `isImpersonating` becomes `true`
5. Yellow banner shows: "Şu anda {TenantName} - {UserName} (ID: X) olarak görüntülüyorsunuz"
6. "Çıkış" button calls `POST /api/admin/exit-impersonation`
7. Backend reads `ImpersonatorId` claim, fetches original SuperAdmin via `IgnoreQueryFilters(["TenantFilter"])`, calls `SignInManager.SignInAsync` for SuperAdmin — cookie is restored
8. Frontend refreshes session; banner disappears; redirects to `/platform/tenants`

## Architecture Decision

**Chosen Approach:** Full User Impersonation via Cookie Claim (refactored Feb 2026)

**Why not X-Tenant-Id header approach?**

- X-Tenant-Id only provides tenant-level context switching
- Does not give the actual user's experience (roles, permissions, user-specific data)
- SuperAdmin identity remains visible in logs and actions

**Why Full Impersonation via Cookie?**

- Exact user experience for accurate troubleshooting
- Proper audit trail with `ImpersonatorId` claim inside the HttpOnly auth cookie
- Can impersonate specific users (TenantAdmin vs TenantStaff)
- User-specific features (profile, settings) work correctly
- No frontend token storage — XSS cannot steal the impersonation session
- No sessionStorage needed — `ImpersonatorId` claim travels with the server-managed cookie

**Why not Bearer token swap (original approach)?**

- ~~Required sessionStorage to preserve original SuperAdmin tokens~~ — eliminated
- ~~Frontend responsible for token lifecycle~~ — now fully server-controlled
- Cookie approach is safer and simpler (server signs new cookie on impersonate/exit)

## Security Considerations

1. **Audit Trail**: Every impersonation session logged with:
   - SuperAdmin ID (impersonator)
   - Target user ID
   - Timestamp
   - Session duration

2. **Cookie Claims**: The auth cookie during impersonation includes:
   - `ImpersonatorId` claim — original SuperAdmin's user ID
   - Standard user claims for the impersonated user (tenant_id, role, email, etc.)
   - Cookie is `HttpOnly` + `Secure` — inaccessible to JavaScript

3. **Restrictions**:
   - Only SuperAdmin can impersonate
   - Cannot impersonate other SuperAdmins
   - Cannot impersonate deleted users

4. **Session Management**:
   - Original SuperAdmin session is restored by re-calling `SignInManager.SignInAsync` on exit (no stored tokens)
   - `IgnoreQueryFilters(["TenantFilter"])` used when fetching SuperAdmin on exit (SuperAdmin has `TenantId = null`)
   - Cookie expiry / logout automatically ends the impersonation session

## Implementation Steps

### Step 1: Backend - Impersonation Infrastructure

**Files:**

- `backend/Application/Admin/Impersonate/ImpersonateUserCommand.cs` (NEW)
- `backend/Application/Admin/Impersonate/ImpersonateUserCommandValidator.cs` (NEW)
- `backend/Domain/Common/Errors/ImpersonationErrors.cs` (NEW)
- `backend/Api/Endpoints/Admin/Impersonation.cs` (NEW)

**What:**
Create the backend impersonation endpoint that:

1. Validates SuperAdmin permission
2. Fetches target user from database (using `IgnoreQueryFilters` to safely access across tenants)
3. Builds additional claims: `ImpersonatorId = currentUser.Id`
4. Calls `SignInManager.SignInAsync(targetUser, additionalClaims)` — overwrites auth cookie in HttpContext
5. Returns `200 OK` with impersonated user info (no tokens — cookie is set via `Set-Cookie` header)

**Backend Code Structure:**

```csharp
// ImpersonateUserCommand.cs
public record ImpersonateUserCommand(int UserId) : ICommand<ImpersonationDto>;

public record ImpersonationDto(
    int ImpersonatedUserId,
    string ImpersonatedUserName,
    string ImpersonatedUserEmail,
    int TenantId,
    string TenantName
);
```

**Testing:**

- Call POST `/api/admin/impersonate/{userId}` as SuperAdmin
- Verify `Set-Cookie` header is present in response (new auth cookie)
- Verify `ImpersonatorId` claim exists when cookie is decoded
- Verify non-SuperAdmin gets 403 Forbidden

---

### Step 2: Backend - Claims Factory Update

**Files:**

- `backend/Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs` (MODIFY)
- `backend/Infrastructure/Authentication/ClaimsPrincipalExtensions.cs` (MODIFY)

**What:**

1. Add `ImpersonatorId` custom claim type constant (`"impersonator_id"`)
2. Add `GetImpersonatorId()` extension method — reads claim from `ClaimsPrincipal`
3. Add `IsImpersonating()` extension method — returns `true` if `ImpersonatorId` claim exists
4. Claims are injected into the cookie via `additionalClaims` parameter in `SignInManager.SignInAsync`

**Testing:**

- Impersonate → decode cookie → verify `impersonator_id` claim present with SuperAdmin's ID
- Normal login → verify no `impersonator_id` claim
- Call `IsImpersonating()` → returns correct boolean

---

### Step 3: Frontend - Impersonation Service & State

**Files:**

- `angular/src/app/core/auth/impersonation.service.ts` (NEW)
- `angular/src/app/core/state/session.store.ts` (MODIFY)

**What:**

1. Create `ImpersonationService`:
   - `impersonate(userId: number)` → calls `POST /api/admin/impersonate/{userId}`; on success, calls `authService.refreshSession()` to reload profile from cookie
   - `exitImpersonation()` → calls `POST /api/admin/exit-impersonation`; on success, calls `authService.refreshSession()`

2. Update `SessionStore`:
   - `impersonatorId` — read from `me` response (populated from `ImpersonatorId` claim via backend)
   - `isImpersonating` — `computed(() => !!session()?.impersonatorId)`

3. No sessionStorage — original SuperAdmin identity is restored server-side by re-signing the cookie

**Testing:**

- Call impersonate → `refreshSession()` → `isImpersonating` becomes `true`
- Cookie holds impersonated user's claims + `ImpersonatorId`
- Call exitImpersonation → `refreshSession()` → `isImpersonating` becomes `false`, session is SuperAdmin again

---

### Step 4: Frontend - Impersonation Banner Component

**Files:**

- `angular/src/app/shared/ui/impersonation-banner/impersonation-banner.ts` (NEW)
- `angular/src/app/shared/ui/impersonation-banner/impersonation-banner.html` (NEW)
- `angular/src/app/shared/ui/index.ts` (MODIFY)

**What:**
Create a sticky banner component that shows when impersonating:

- Yellow/orange warning background (severity: warn)
- Text: "Şu anda {TenantName} - {UserName} (ID: {UserId}) olarak görüntülüyorsunuz"
- "Çıkış" (Exit) button to end impersonation
- Fixed position at top of viewport

**UI Design:**

```
┌──────────────────────────────────────────────────────────────────────┐
│ ⚠️ Şu anda "Altın Mücevherat" - Ahmet Yılmaz (ID: 42) olarak        │
│    görüntülüyorsunuz                                    [Çıkış]     │
└──────────────────────────────────────────────────────────────────────┘
```

**Testing:**

- Banner visible only when `isImpersonating` is true
- Shows correct tenant name and user info
- Exit button calls `exitImpersonation()`
- Banner hidden after exit

---

### Step 5: Frontend - App Layout Integration

**Files:**

- `angular/src/app/app.ts` (MODIFY)
- `angular/src/app/app.html` (MODIFY)

**What:**

1. Add `ImpersonationBanner` to app root
2. Show banner at top when impersonating
3. Ensure banner is above all other content

**Testing:**

- Navigate app while impersonating → banner always visible
- Banner doesn't overlap with content
- Banner scrolls with page or stays fixed

---

### Step 6: Frontend - User Management "Login As" Button

**Files:**

- `angular/src/app/features/admin/user-management/user-management.ts` (MODIFY)
- `angular/src/app/features/admin/user-management/user-management.html` (MODIFY)

**What:**

1. Inject `ImpersonationService` and `SessionStore`
2. Add "Login As" button to user actions (only visible to SuperAdmin)
3. Button icon: `pi-sign-in` or `pi-user`
4. Tooltip: "Bu kullanıcı olarak giriş yap"
5. On click: call `impersonationService.impersonate(user.id)`
6. After impersonation: close modal, redirect to home

**Button Placement:**

```html
<!-- In user actions column, before edit button -->
@if (sessionStore.isSuperAdmin()) {
<p-button
  icon="pi pi-sign-in"
  [rounded]="true"
  [text]="true"
  severity="success"
  (onClick)="loginAs(user)"
  pTooltip="Bu kullanıcı olarak giriş yap"
/>
}
```

**Testing:**

- Button visible only for SuperAdmin
- Click triggers impersonation
- Success → modal closes, redirected to home
- Banner appears showing impersonation active

---

### Step 7: Backend - Audit Logging [NEEDS CLARIFICATION]

**Files:**

- `backend/Domain/Common/Audit/ImpersonationAuditLog.cs` (NEW)
- `backend/Infrastructure/Data/Configurations/ImpersonationAuditLogConfiguration.cs` (NEW)
- `backend/Application/Common/Interfaces/IAuditService.cs` (NEW or MODIFY)

**What:**
Create audit logging for impersonation events:

- Entity: ImpersonationAuditLog
- Fields: Id, ImpersonatorId, TargetUserId, TargetTenantId, StartedAt, EndedAt, IpAddress
- Log on: impersonate start, impersonate end

**[NEEDS CLARIFICATION]:**

- Should audit logs be queryable by SuperAdmin? (e.g., "Show all impersonation history")
- Should we notify the impersonated user? (e.g., email notification)
- Retention policy for audit logs?

**Testing:**

- Impersonate user → audit record created
- Exit impersonation → EndedAt updated
- Query audit logs → shows all impersonation history

---

## API Contract

### POST `/api/admin/impersonate/{userId}`

**Authorization:** SuperAdmin only

**Response:** `200 OK` — auth cookie replaced via `Set-Cookie` header

```json
{
  "impersonatedUserId": 42,
  "impersonatedUserName": "Ahmet Yılmaz",
  "impersonatedUserEmail": "ahmet@example.com",
  "tenantId": 5,
  "tenantName": "Altın Mücevherat"
}
```

> No tokens in response body. The new session is delivered as an `HttpOnly` auth cookie.

**Errors:**

- 401 Unauthorized - Not authenticated
- 403 Forbidden - Not SuperAdmin
- 404 Not Found - User not found
- 400 Bad Request - Cannot impersonate SuperAdmin

---

### POST `/api/admin/exit-impersonation`

**Authorization:** Any authenticated user with `ImpersonatorId` claim

**Response:** `200 OK` — auth cookie replaced (SuperAdmin's session restored)

**Errors:**

- 401 Unauthorized - Not authenticated
- 404 Not Found - Original SuperAdmin not found (`ImpersonatorId` claim points to deleted/missing user)

---

## Open Questions for User Feedback

1. **Audit Logging Scope**: Should we create a full audit logging system, or is console/file logging sufficient for MVP?

2. **Impersonation from Tenants Page**: Should there also be a quick "Login as Admin" button directly on the tenants list (to login as the tenant's admin user)?

3. **User Notification**: Should we notify the user when their account was impersonated?

4. **Session Duration**: Should impersonation sessions have a maximum duration (auto-expire)?

5. **Exit Behavior**: After exiting impersonation, should the user be redirected to:
   - The tenants management page?
   - The home page?
   - Stay on current page?
