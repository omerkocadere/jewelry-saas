using System.Security.Claims;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Extension methods for configuring ASP.NET Core Identity services.
/// </summary>
public static class IdentityServiceExtensions
{
    /// <summary>
    /// Adds ASP.NET Core Identity services configured for cookie-based authentication.
    /// AddIdentityApiEndpoints is kept for the authentication it sets up, not for its endpoints: the app maps none of
    /// them (MapIdentityApi is gone). Its default scheme reads the cookie and answers an anonymous call with a 401; every
    /// sign-in, a scheme-less one included, writes the cookie, so no bearer token is ever issued.
    ///
    /// Cookie Authentication:
    /// - Auth cookie: 7 days sliding expiration (inactive users auto-logout)
    /// - Active users: never forced to re-authenticate (B2B SaaS standard)
    /// - SecurityStamp validation every 3 min → password/role changes + concurrent-session detection take effect within 3 min
    ///
    /// Security Note (Microsoft Learn):
    /// "We recommend using cookies for browser-based apps instead of tokens
    /// because the browser handles cookies without exposing them to JavaScript."
    /// </summary>
    public static IServiceCollection AddIdentityServices(this IServiceCollection services, IHostEnvironment environment)
    {
        services
            .AddIdentityApiEndpoints<ApplicationUser>(options =>
            {
                // ═══════════════════════════════════════════════════════════════
                // PASSWORD SETTINGS
                // Only minimum length is enforced — complexity rules (digit, upper/lower,
                // special character) are intentionally disabled to avoid friction for
                // store-staff users who don't benefit from forced complexity.
                // Brute-force protection is handled by the lockout policy below.
                // ═══════════════════════════════════════════════════════════════
                options.Password.RequireDigit = false; // Default: true  - disabled: complexity not enforced
                options.Password.RequireLowercase = false; // Default: true  - disabled: complexity not enforced
                options.Password.RequireUppercase = false; // Default: true  - disabled: complexity not enforced
                options.Password.RequireNonAlphanumeric = false; // Default: true  - disabled: complexity not enforced
                options.Password.RequiredLength = PasswordRules.MinLength; // Default: 6 - the only active constraint
                options.Password.RequiredUniqueChars = 0; // Default: 1     - disabled: no unique-character requirement

                // ═══════════════════════════════════════════════════════════════
                // LOCKOUT SETTINGS
                // Brute force protection - temporarily lock account after too many failed attempts
                // ═══════════════════════════════════════════════════════════════
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5); // Default: 5 min  - Lockout duration
                options.Lockout.MaxFailedAccessAttempts = 5; // Default: 5      - Max failed attempts before lockout
                options.Lockout.AllowedForNewUsers = true; // Default: true   - New users can also be locked out

                // ═══════════════════════════════════════════════════════════════
                // USER SETTINGS
                // Username and email rules
                // ═══════════════════════════════════════════════════════════════
                options.User.AllowedUserNameCharacters = // Default: same characters
                    "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";
                options.User.RequireUniqueEmail = true; // Default: false  - Email must be unique (changed to true)

                // ═══════════════════════════════════════════════════════════════
                // SIGN-IN SETTINGS
                // Authentication requirements
                // ═══════════════════════════════════════════════════════════════
                options.SignIn.RequireConfirmedEmail = false; // Disabled - requires SMTP setup. Enable when email service is configured.
                options.SignIn.RequireConfirmedPhoneNumber = false; // Default: false - Phone verification is optional
            })
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddErrorDescriber<LocalizedIdentityErrorDescriber>() // Localized via Accept-Language header
            .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>();

        // AddIdentityApiEndpoints makes its composite the default for every action, and the composite forwards to the
        // bearer: a sign-in that named no scheme would hand out a bearer token, which no cookie check revokes and which
        // outlives a password change. Sign-in and sign-out are the cookie's; authenticate and challenge stay the
        // composite's, whose challenge is the 401 an anonymous API call gets.
        services.Configure<AuthenticationOptions>(options =>
        {
            options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignOutScheme = IdentityConstants.ApplicationScheme;
        });

        // ═══════════════════════════════════════════════════════════════════════
        // COOKIE AUTHENTICATION CONFIGURATION
        // ConfigureApplicationCookie configures IdentityConstants.ApplicationScheme
        // which is registered by AddIdentityApiEndpoints above — the scheme UserAuthService signs in with.
        // ═══════════════════════════════════════════════════════════════════════
        services.ConfigureApplicationCookie(options =>
        {
            // ─── Cookie identity ───────────────────────────────────────────────

            // Default: ".AspNetCore.Identity.Application"
            // Custom name avoids leaking framework info in browser DevTools
            options.Cookie.Name = ".KuyumSmart.Auth";

            // ─── Security attributes ───────────────────────────────────────────

            // HttpOnly: Default: true — JavaScript cannot access this cookie (XSS protection).
            // Not set explicitly — the default is correct and sufficient.

            // Production: SameSite=Lax — frontend and API are same-origin, cross-origin Fetch doesn't occur.
            // Development: SameSite=None — frontend (localhost:4201) and API (api.kuyumsmart.com) are
            //   different origins. Lax blocks cross-origin Fetch → every request returns 401.
            //   SameSite=None requires Secure=true — browsers silently reject it without the Secure flag.
            // SecurePolicy.Always: API is always behind HTTPS (Cloudflare in dev, infra in prod).
            //   Cloudflare may terminate TLS and forward HTTP internally — SameAsRequest would see
            //   HTTP and skip the Secure flag, breaking SameSite=None silently in dev.
            options.Cookie.SameSite = environment.IsDevelopment() ? SameSiteMode.None : SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;

            // ─── Session lifetime ──────────────────────────────────────────────

            // Default: TimeSpan.FromDays(14)
            // Set to 7 days: if a user doesn't touch the app for 7 days they must re-login.
            // Why 7 days (not 14): shorter window limits stolen-cookie exposure.
            // Why not shorter (e.g. 1 day): B2B SaaS users (store employees) access daily;
            // forcing weekend re-logins degrades UX with zero security benefit.
            options.ExpireTimeSpan = TimeSpan.FromDays(7);

            // Default: true
            // With SlidingExpiration=true an active user is NEVER logged out — each request
            // that arrives in the second half of the window resets the 7-day timer.
            //
            // ┌─────────────────────────────────────────────────────────────────┐
            // │  "Aktif kullanıcı hiç logout olmaz" — Is this a good thing?     │
            // │                                                                 │
            // │  ✅ For B2B SaaS (store employees working daily): YES.          │
            // │     Notion, GitHub, Figma, linear.app all behave this way.      │
            // │     Interrupting working staff with re-auth is disruptive.      │
            // │                                                                 │
            // │  ✅ Security concern is mitigated by SecurityStamp validation   │
            // │     (configured below). A stolen cookie from a user whose       │
            // │     password was changed is invalidated within 3 minutes.       │
            // │                                                                 │
            // │  ❌ For banking/healthcare: disable sliding, use absolute 1h.   │
            // │     KuyumSmart is store management — not that threat model.     │
            // └─────────────────────────────────────────────────────────────────┘
            options.SlidingExpiration = true;

            // ─── API endpoint behavior (.NET 10+) ─────────────────────────────
            // .NET 10 breaking change: API endpoints (TypedResults, [FromBody])
            // automatically return 401/403 instead of redirecting to login page.
            // OnRedirectToLogin / OnRedirectToAccessDenied overrides are NOT needed.
            // Source: https://learn.microsoft.com/aspnet/core/breaking-changes/10/cookie-authentication-api-endpoints
        });

        // ═══════════════════════════════════════════════════════════════════════
        // SECURITY STAMP VALIDATION
        // Periodically re-validates the user's security stamp against the database.
        // Security stamp changes on: password change, role change, email change,
        // external login added/removed, two-factor enabled/disabled.
        // When stamp changes, all active sessions for that user are invalidated
        // on the next request after the ValidationInterval.
        // ═══════════════════════════════════════════════════════════════════════
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            // Default: TimeSpan.FromMinutes(30)
            // Reduced to 3 minutes for concurrent-session detection:
            // when a new login occurs on another device the old session is invalidated
            // within ≤ 3 minutes — acceptable UX for a B2B store app.
            // Trade-off vs 1 min: 3x fewer DB queries (single PK SELECT per user per interval).
            options.ValidationInterval = TimeSpan.FromMinutes(3);

            // ── Impersonation claim preservation ──────────────────────────────
            // When the SecurityStampValidator fires it rebuilds the ClaimsPrincipal
            // via ApplicationUserClaimsPrincipalFactory. The runtime-only impersonator_id
            // claim (not stored on the user entity) would be lost without this callback.
            options.OnRefreshingPrincipal = context =>
            {
                var impersonatorClaim = context.CurrentPrincipal?.FindFirst(
                    ClaimsPrincipalExtensions.ImpersonatorIdClaimType
                );

                if (impersonatorClaim is not null && context.NewPrincipal?.Identity is ClaimsIdentity identity)
                {
                    identity.AddClaim(new Claim(impersonatorClaim.Type, impersonatorClaim.Value));
                }

                return Task.CompletedTask;
            };
        });

        // Replace the default SecurityStampValidator with SessionVersionStampValidator.
        // This overrides VerifySecurityStamp to additionally compare the "sv" (SessionVersion)
        // claim from the cookie against the DB value, rejecting sessions that were displaced
        // by a newer login on another device. Uses TryAddScoped-safe Replace to avoid
        // duplicate registrations with the one registered by AddIdentityApiEndpoints.
        services.Replace(ServiceDescriptor.Scoped<ISecurityStampValidator, SessionVersionStampValidator>());

        // The platform lookups a tenant's request may make, and the sign-in's own three (its two lookups and the
        // session-version bump), which UserAuthService takes from the concrete type.
        services.AddScoped<IdentityDirectory>();
        services.AddScoped<IIdentityDirectory>(provider => provider.GetRequiredService<IdentityDirectory>());

        // A TV's own cookie, beside Identity's. AddAuthentication() with no argument keeps the default
        // scheme AddIdentityApiEndpoints set; only the screen's endpoints ever name this one.
        services.AddAuthentication().AddPriceScreenCookie(environment);

        return services;
    }
}
