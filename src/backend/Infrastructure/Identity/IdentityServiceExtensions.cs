using KuyumSmart.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Extension methods for configuring ASP.NET Core Identity services.
/// </summary>
public static class IdentityServiceExtensions
{
    /// <summary>
    /// Adds ASP.NET Core Identity services configured for API-based authentication.
    /// Uses AddIdentityApiEndpoints for SPA/Mobile clients.
    ///
    /// Bearer Token Configuration:
    /// - Access Token: 1 hour (default) - Short-lived, stored in client memory
    /// - Refresh Token: 14 days (default) - Stored in client sessionStorage/localStorage
    ///
    /// Security Note (Microsoft Learn):
    /// "We recommend using cookies for browser-based apps instead of tokens
    /// because the browser handles cookies without exposing them to JavaScript.
    /// If you opt to use token-based security in web apps, you're responsible
    /// for ensuring the tokens are kept secure."
    ///
    /// For SPA + Mobile hybrid scenarios, bearer tokens are acceptable.
    /// </summary>
    public static IServiceCollection AddIdentityServices(this IServiceCollection services)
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

        // Configure Bearer Token options
        // Using .NET defaults as recommended by Microsoft Learn:
        // - BearerTokenExpiration: 1 hour (default)
        // - RefreshTokenExpiration: 14 days (default)
        //
        // Uncomment below to customize token expiration if needed:
        // services.Configure<BearerTokenOptions>(
        //     IdentityConstants.BearerScheme,
        //     options =>
        //     {
        //         // Default: 1 hour - reduce for higher security, increase for better UX
        //         options.BearerTokenExpiration = TimeSpan.FromHours(1);
        //
        //         // Default: 14 days - how long user stays logged in without re-auth
        //         options.RefreshTokenExpiration = TimeSpan.FromDays(14);
        //     }
        // );

        return services;
    }
}
