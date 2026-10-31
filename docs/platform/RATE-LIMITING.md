# Rate limiting

Code: `Api/Extensions/RateLimitingExtensions.cs` (limiters), `RateLimitPolicies` (names),
`RateLimitingOptions` (validated budgets), `appsettings.json` → `RateLimiting` (the numbers).

## Shape

- **Global budget** on every endpoint, partitioned `user:{id}` when signed in, `ip:{network}` otherwise.
- **Named policies** chain on top via `.RequireRateLimiting(RateLimitPolicies.X)`; both must admit
  the request.
- **Every limiter is a token bucket** refilling one permit per `Window / PermitLimit`, so each 429
  carries a `Retry-After` of one refill interval. A sliding window never sets `RetryAfter`. A fixed
  window reports the whole window, and it admits double the budget across a window edge.
- **Budgets are configuration** (`{ "PermitLimit", "Window" }` per budget), validated at startup and
  read once, so a change needs a restart.

## When an endpoint needs a policy

An endpoint that is anonymous, handles credentials, sends email, or spends credit needs one. Plain
authenticated CRUD needs only the global budget.

The exception: an anonymous endpoint that holds nothing and answers only to an unguessable secret,
such as the TV pairing poll (`screen/pairing/complete`, 32 random bytes). A budget there guards
nothing, and one tight enough to matter would trip on a tenant pairing ten TVs behind one address.

**Adding a policy** takes a constant in `RateLimitPolicies`, a `[ValidateObjectMembers]` budget in
`RateLimitingOptions`, and a line in `appsettings.json`.

## Policies

Budgets live in `appsettings.json`; this table says what each policy keys on and why it exists.

| `RateLimitPolicies.`     | Partition                                 | Guards against                                        |
| ------------------------ | ----------------------------------------- | ----------------------------------------------------- |
| `Login`                  | client network                            | brute force / credential stuffing                     |
| `Register`               | client network                            | tenant farming for welcome credit                     |
| `PublicScan`             | client network · **user** on `StaffScan`  | catalog enumeration / scraping                        |
| `PublicImage`            | client network                            | same, sized for an RFID sweep                         |
| `AiGeneration`           | **tenant**, admitted roles only           | bursting the GPU render queue                         |
| `PasswordChange`         | **user** (network fallback)               | a stolen session guessing the account's password      |
| `PasswordReset`          | **user** (network fallback)               | a stolen admin session taking accounts over by reset  |
| `PriceScreenCode`        | client network                            | a TV's code holding server memory                     |
| `PriceScreenClaim`       | **user** (network fallback)               | guessing another tenant's TV code                       |
| `IntegrationCredentials` | **tenant**, owner only                    | guessing a third party's credentials through us       |
| `PlatformCredentials`    | **user** (network fallback)               | the same, from the platform admin's invoicing screens |

- **`PublicScan` has two budgets** (`ScanBucket`). A signed-in caller reading its own tenant's pieces
  (`codeType` absent or `OwnTenant`) is counted per user on `StaffScan`, because a whole tenant sits
  behind one address and the till reads every barcode through this endpoint. Everyone else stays on
  the per-network budget: anonymous callers, and any request for another tenant's catalogue.
- **A budget the whole tenant shares is spent only by a role the endpoint admits** (`TenantBucket`). The
  limiter runs before authorization (Microsoft's order, so a flood is shed before any work). A bucket
  keyed by tenant alone could therefore be drained by a StoreStaff about to be refused, locking the
  owner out.
- **A per-user bucket belongs to the person sending the request** (`UserOrNetwork`): an impersonating SuperAdmin
  spends their own, never the budget of the user whose session they wear.
- **`PasswordChange` is the only brake on guessing through the profile.** A wrong current password does
  not count towards Identity's lockout (`UserManager.ChangePasswordAsync` never records a failure), so a
  session that is not the owner's could otherwise guess at the global rate.

## Client address and logging

- **Client address comes from `ClientAddressExtensions`.** Limiters key on `GetClientNetwork()`: an
  IPv4 address, or an IPv6 **/64**, since one subscriber holds a whole /64. Logs use `GetClientIp()`.
  Never read `RemoteIpAddress` directly.
- **A 429 is a localized `ProblemDetails`**, and its completion log is raised to Warning.
- **`ClientIp` is logged on refused (4xx) requests only**, so a customer opening a QR page leaves no
  address in Grafana.
- **`UseIdentityEnrichment()` sits between authentication and the limiter**, so a rejected signed-in
  request still carries `UserId` / `TenantId`.
