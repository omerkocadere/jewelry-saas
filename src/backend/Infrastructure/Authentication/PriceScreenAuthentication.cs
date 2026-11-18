using System.Globalization;
using System.Security.Claims;
using KuyumSmart.Application.PriceScreens.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// How a TV proves which price screen it is: its own cookie scheme, issued once when a phone claims its
/// pairing code.
/// </summary>
/// <remarks>
/// <para><b>Not a staff session.</b> A TV logged in as a person would sign that person out (one session
/// per account) and carry every permission they hold. The screen's principal carries its tenant and its
/// screen — the tenant claim is what makes every query it sends run inside its own tenant — and nothing
/// else: no store (the screen's own row names that), no user, no role, so no staff policy ever admits
/// it.</para>
///
/// <para><b>One scheme per endpoint, never two.</b> ASP.NET merges the identities of every scheme a
/// policy lists, and a browser holding a staff cookie too — an admin opening <c>/tv</c> on their own
/// phone — sends both to the screen's routes. The policy is what keeps them apart: the screen's
/// endpoints name this scheme alone (<c>PriceScreenPolicy</c>), and authorization hands the endpoint
/// that scheme's principal and nothing else. The cookie's path only keeps the screen's cookie off every
/// other route.</para>
/// </remarks>
public static class PriceScreenAuthentication
{
    public const string Scheme = "PriceScreen";

    /// <summary>The only routes the cookie travels to.</summary>
    public const string CookiePath = "/api/PriceScreens/screen";

    public static ClaimsPrincipal CreatePrincipal(PairedScreen screen) =>
        new(
            new ClaimsIdentity(
                [
                    new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, Invariant(screen.TenantId)),
                    new Claim(ClaimsPrincipalExtensions.PriceScreenIdClaimType, Invariant(screen.ScreenId)),
                ],
                Scheme
            )
        );

    /// <summary>Registers the screen's cookie beside Identity's, leaving Identity the default scheme.</summary>
    public static AuthenticationBuilder AddPriceScreenCookie(
        this AuthenticationBuilder builder,
        IHostEnvironment environment
    ) =>
        builder.AddCookie(
            Scheme,
            options =>
            {
                options.Cookie.Name = ".KuyumSmart.Screen";
                options.Cookie.Path = CookiePath;
                options.Cookie.HttpOnly = true;
                // Same reasoning as the staff cookie: the dev frontend reaches the API cross-site through
                // the tunnel; production serves both from one origin.
                options.Cookie.SameSite = environment.IsDevelopment() ? SameSiteMode.None : SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;

                // Chrome caps a cookie at 400 days. Sliding renews it on every connect, so a TV that is on
                // at all is never signed out by time — only by an admin removing it.
                options.ExpireTimeSpan = TimeSpan.FromDays(400);
                options.SlidingExpiration = true;

                // An API answers, it never redirects: 401 is "this TV is not paired", which the TV turns
                // into its pairing code.
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            }
        );

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
