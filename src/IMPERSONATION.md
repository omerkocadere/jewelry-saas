# SuperAdmin "Login As" Impersonation Feature

**Branch:** `feature/superadmin-impersonation`
**Description:** Enable SuperAdmin users to impersonate tenant users for support and debugging purposes
**Status:** ✅ COMPLETED

## Goal

Allow SuperAdmin users to temporarily "Login As" any tenant user, experiencing the system exactly as that user would. This is critical for customer support scenarios where SuperAdmin needs to troubleshoot issues or verify user experiences.

## Implementation Summary

### Backend Changes

1. **ImpersonationErrors.cs** - Domain error definitions
2. **IUserManager.GenerateBearerTokensAsync** - Token generation with impersonator claim
3. **ClaimsPrincipalExtensions** - Added `impersonator_id` claim type and helpers
4. **ImpersonateUserCommand** - CQRS command for impersonation
5. **Impersonation.cs** - API endpoint `POST /api/admin/impersonate/{userId}`

### Frontend Changes

1. **ImpersonationService** - Token swap, session preservation
2. **ImpersonationBannerComponent** - Yellow warning banner with tenant/user info
3. **App integration** - Banner added to root component
4. **UserManagement** - "Login As" button for SuperAdmin

## How It Works

1. SuperAdmin clicks "Login As" button on a user in UserManagement
2. Frontend stores original SuperAdmin tokens in sessionStorage
3. Backend generates new tokens for target user with `impersonator_id` claim
4. Frontend swaps tokens and fetches new user profile
5. Yellow banner shows: "Şu anda {TenantName} - {UserName} (ID: X) olarak görüntülüyorsunuz"
6. "Çıkış" button restores original SuperAdmin session
7. Redirects to `/platform/tenants` after exit

## Architecture Decision

**Chosen Approach:** Full User Impersonation with Token Generation

**Why not X-Tenant-Id header approach?**
- X-Tenant-Id only provides tenant-level context switching
- Does not give the actual user's experience (roles, permissions, user-specific data)
- SuperAdmin identity remains visible in logs and actions

**Why Full Impersonation?**
- Exact user experience for accurate troubleshooting
- Proper audit trail with `impersonator_id` claim in tokens
- Can impersonate specific users (TenantAdmin vs TenantStaff)
- User-specific features (profile, settings) work correctly

## Security Considerations

1. **Audit Trail**: Every impersonation session logged with:
   - SuperAdmin ID (impersonator)
   - Target user ID
   - Timestamp
   - Session duration

2. **Token Claims**: Impersonated tokens include:
   - `impersonator_id` claim to identify the original SuperAdmin
   - Standard user claims for the impersonated user

3. **Restrictions**:
   - Only SuperAdmin can impersonate
   - Cannot impersonate other SuperAdmins
   - Cannot impersonate deleted users

4. **Session Management**:
   - Original SuperAdmin tokens preserved in separate storage
   - Clear "Exit Impersonation" mechanism
   - Automatic session end on browser close (impersonation state in memory)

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
2. Fetches target user from database
3. Generates new ClaimsPrincipal with `impersonator_id` claim
4. Uses ASP.NET Core Identity's `SignInAsync` to generate bearer tokens
5. Returns new access/refresh tokens to frontend

**Backend Code Structure:**
```csharp
// ImpersonateUserCommand.cs
public record ImpersonateUserCommand(int UserId) : ICommand<ImpersonationResponse>;

public record ImpersonationResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    int ImpersonatedUserId,
    string ImpersonatedUserName,
    string ImpersonatedUserEmail,
    int TenantId,
    string TenantName
);
```

**Testing:**
- Call POST `/api/admin/impersonate/{userId}` as SuperAdmin
- Verify new tokens are returned
- Verify `impersonator_id` claim exists in new token
- Verify non-SuperAdmin gets 403 Forbidden

---

### Step 2: Backend - Claims Factory Update

**Files:**
- `backend/Infrastructure/Identity/ApplicationUserClaimsPrincipalFactory.cs` (MODIFY)
- `backend/Infrastructure/Authentication/ClaimsPrincipalExtensions.cs` (MODIFY)

**What:**
1. Add `impersonator_id` custom claim type constant
2. Update `GenerateClaimsAsync` to accept optional impersonatorId parameter
3. Add `GetImpersonatorId()` extension method
4. Add `IsImpersonating()` extension method

**Testing:**
- Generate token with impersonator_id → verify claim present
- Generate normal token → verify no impersonator_id claim
- Call `IsImpersonating()` → returns correct boolean

---

### Step 3: Frontend - Impersonation Service & State

**Files:**
- `angular/src/app/core/auth/impersonation.service.ts` (NEW)
- `angular/src/app/core/state/session.store.ts` (MODIFY)

**What:**
1. Create `ImpersonationService`:
   - `impersonate(userId: number)` → calls API, swaps tokens
   - `exitImpersonation()` → restores original tokens
   - `isImpersonating$` signal → current impersonation state
   - `originalUser$` signal → SuperAdmin info during impersonation

2. Update `SessionStore`:
   - Add `impersonatedBy` field to track original SuperAdmin
   - Add `isImpersonating` computed signal

3. Store original SuperAdmin tokens in sessionStorage (temporary)

**Testing:**
- Call impersonate → session changes to impersonated user
- `isImpersonating` returns true
- Original SuperAdmin data preserved
- Call exitImpersonation → session restored to SuperAdmin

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

**Response:**
```json
{
  "accessToken": "eyJhbG...",
  "refreshToken": "abc123...",
  "expiresIn": 3600,
  "impersonatedUserId": 42,
  "impersonatedUserName": "Ahmet Yılmaz",
  "impersonatedUserEmail": "ahmet@example.com",
  "tenantId": 5,
  "tenantName": "Altın Mücevherat"
}
```

**Errors:**
- 401 Unauthorized - Not authenticated
- 403 Forbidden - Not SuperAdmin
- 404 Not Found - User not found
- 400 Bad Request - Cannot impersonate SuperAdmin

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
