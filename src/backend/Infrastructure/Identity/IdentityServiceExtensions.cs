using KuyumSmart.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Extension methods for configuring ASP.NET Core Identity services.
/// </summary>
public static class IdentityServiceExtensions
{
    /// <summary>
    /// Adds ASP.NET Core Identity services configured for cookie-based authentication.
    /// Uses AddIdentityApiEndpoints which registers both the ApplicationScheme (cookie)
    /// and BearerScheme simultaneously — clients choose via ?useCookies=true query param.
    ///
    /// Cookie Authentication:
    /// - Auth cookie: 7 days sliding expiration (inactive users auto-logout)
    /// - Active users: never forced to re-authenticate (B2B SaaS standard)
    /// - SecurityStamp validation every 5 min → password/role changes take effect within 5 min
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
                // Strong password policy - protection against brute force and dictionary attacks
                // ═══════════════════════════════════════════════════════════════
                options.Password.RequireDigit = true; // Default: true  - At least 1 digit (0-9)
                options.Password.RequireLowercase = true; // Default: true  - At least 1 lowercase letter (a-z)
                options.Password.RequireUppercase = true; // Default: true  - At least 1 uppercase letter (A-Z)
                options.Password.RequireNonAlphanumeric = true; // Default: true  - At least 1 special character (!@#$%^&* etc.)
                options.Password.RequiredLength = 6; // Default: 6     - Minimum 6 characters
                options.Password.RequiredUniqueChars = 1; // Default: 1     - At least 1 unique character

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
            .AddErrorDescriber<TurkishIdentityErrorDescriber>() // Turkish error messages
            .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>();

        // ═══════════════════════════════════════════════════════════════════════
        // COOKIE AUTHENTICATION CONFIGURATION
        // ConfigureApplicationCookie configures IdentityConstants.ApplicationScheme
        // which is registered by AddIdentityApiEndpoints above.
        // Client selects cookie auth by calling /login?useCookies=true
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

            // Default: CookieSecurePolicy.SameAsRequest
            // Production: Always → cookie only sent over HTTPS
            // Development: SameAsRequest → HTTP also works (no HTTPS required locally)
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;

            // Production: SameSite=Lax — blocks cross-site POST (our CSRF protection strategy).
            // We intentionally do NOT use antiforgery tokens because:
            //   1. UseAntiforgery() does not validate [FromBody] JSON endpoints in Minimal API
            //   2. SameSite=Lax + JSON Content-Type already prevents CSRF attacks
            //   3. Angular's withXsrfConfiguration() doesn't work cross-origin (different port)
            // Strict would break external link navigation (user loses auth context).
            //
            // Development: SameSite=None — required when frontend (localhost:4201) and API
            // (api.kuyumsmart.com via Cloudflare) are on different origins. SameSite=Lax
            // would silently block cookie sending on cross-origin Fetch requests.
            // Security: CORS AllowCredentials() + SetIsOriginAllowed() still enforces
            // allowed origins in dev. Production is unaffected — Lax is used there.
            options.Cookie.SameSite = environment.IsDevelopment() ? SameSiteMode.None : SameSiteMode.Lax;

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
            // │     password was changed is invalidated within 5 minutes.       │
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
            // Reduced to 5 minutes: security events (password change, account disable)
            // take effect quickly. This is the primary revocation mechanism.
            // Trade-off: one DB query per user per 5 min — negligible for OLTP workloads.
            options.ValidationInterval = TimeSpan.FromMinutes(5);
        });

        return services;
    }
}
