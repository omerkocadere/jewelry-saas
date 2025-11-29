# KuyumSmart Identity Implementation

## Architecture Decision: Token-Mediating Backend Pattern

**Date:** November 28, 2025  
**Status:** In Progress  
**Branch:** main

### Why Token-Mediating Backend?

Per IETF OAuth 2.0 for Browser-Based Applications (draft-ietf-oauth-browser-based-apps-25):

| Pattern                    | Security | Mobile Support  | Chosen  |
| -------------------------- | -------- | --------------- | ------- |
| BFF (Backend-for-Frontend) | Highest  | ❌ Cookie-based | No      |
| Token-Mediating Backend    | Good     | ✅ Native       | **Yes** |
| Browser-Only OAuth         | Low      | ✅ Native       | No      |

**Reason:** Mobile app support required. Token-Mediating provides acceptable security with:

- Short-lived access tokens (15 min)
- Server-managed refresh tokens (never exposed to client)
- Platform-specific secure storage on mobile

---

## Implementation Status

### ✅ Completed

1. **Jason Taylor Clean Architecture Pattern**

   - Identity in Infrastructure layer
   - Domain stays clean with `IUser` interface
   - No Identity dependencies in Domain

2. **ApplicationUser Configuration**

   - `IdentityUser<int>` (integer primary key)
   - Implements `IUser` interface for navigation
   - Audit fields: Created, LastModified, IsDeleted

3. **Bearer Token Configuration** (`IdentityServiceExtensions.cs`)

   ```csharp
   options.BearerTokenExpiration = TimeSpan.FromMinutes(15);  // Access Token
   options.RefreshTokenExpiration = TimeSpan.FromDays(7);     // Refresh Token
   ```

4. **MapIdentityApi Endpoints** (`Users.cs`)

   - POST `/api/users/register`
   - POST `/api/users/login`
   - POST `/api/users/refresh`
   - POST `/api/users/manage/2fa`
   - GET/POST `/api/users/manage/info`

5. **Angular AuthService** (`auth.service.ts`)

   - Signal-based in-memory access token storage
   - sessionStorage for refresh token
   - Auto-refresh on app init
   - Login/logout/refresh methods

6. **HTTP Interceptor** (`auth.interceptor.ts`)
   - Adds `Authorization: Bearer <token>` header
   - Handles 401 → attempts token refresh
   - Queues requests during refresh
   - Redirects to login on failure

### 🔲 TODO

7. **Mobile Storage (Future)**
   - iOS: Keychain
   - Android: EncryptedSharedPreferences
   - .NET MAUI: SecureStorage

---

## Security Configuration

### Token Lifetimes

| Token Type    | Lifetime   | Storage Location                  |
| ------------- | ---------- | --------------------------------- |
| Access Token  | 15 minutes | Client (sessionStorage/memory)    |
| Refresh Token | 7 days     | Server-side (Data Protection API) |

### XSS Mitigation

- Short access token lifetime limits damage window
- Refresh token never sent to client directly
- CSP headers recommended in production

### IETF Compliance

- ✅ PKCE (built into MapIdentityApi)
- ✅ Refresh token rotation (default behavior)
- ✅ Confidential client (server handles tokens)

---

## Files Modified

```
backend/
├── Domain/
│   └── Common/
│       └── IUser.cs                    # Interface for navigation properties
├── Infrastructure/
│   ├── Identity/
│   │   ├── ApplicationUser.cs          # IdentityUser<int> + IUser
│   │   └── IdentityServiceExtensions.cs # Bearer token config (15min/7day)
│   └── Data/
│       └── ApplicationDbContext.cs     # IdentityDbContext<ApplicationUser, IdentityRole<int>, int>
└── Api/
    └── Endpoints/
        └── Users.cs                    # MapIdentityApi<ApplicationUser>

angular/
└── src/app/
    └── core/
        ├── auth/
        │   ├── auth.service.ts         # Signal-based auth ✅
        │   ├── session.store.ts        # User session state
        │   └── index.ts                # Barrel exports
        ├── interceptors/
        │   ├── auth.interceptor.ts     # Bearer token + 401 handling ✅
        │   └── index.ts                # Barrel exports
        └── api/
            └── api-client.ts           # NSwag generated client
```

---

## Testing Endpoints

```bash
# Register
curl -X POST http://localhost:5122/api/users/register \
  -H "Content-Type: application/json" \
  -d '{"email":"test@example.com","password":"Test123!"}'

# Login
curl -X POST http://localhost:5122/api/users/login \
  -H "Content-Type: application/json" \
  -d '{"email":"test@example.com","password":"Test123!"}'

# Response:
# {
#   "tokenType": "Bearer",
#   "accessToken": "...",
#   "expiresIn": 900,        # 15 minutes
#   "refreshToken": "..."
# }

# Refresh
curl -X POST http://localhost:5122/api/users/refresh \
  -H "Content-Type: application/json" \
  -d '{"refreshToken":"..."}'
```

---

## References

- [IETF OAuth 2.0 for Browser-Based Apps](https://datatracker.ietf.org/doc/html/draft-ietf-oauth-browser-based-apps)
- [ASP.NET Core Identity API Endpoints](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-api-authorization)
- [Jason Taylor Clean Architecture](https://github.com/jasontaylordev/CleanArchitecture)
