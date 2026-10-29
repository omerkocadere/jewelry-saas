using System.Security.Claims;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Extends the default <see cref="SecurityStampValidator{TUser}"/> to also validate the
/// SessionVersion claim on every security-stamp check interval.
///
/// How it works:
///   1. The SecurityStamp is checked against the DB, as the base class checks it (every ValidationInterval).
///   2. If the stamp matches, we additionally compare the "sv" claim in the cookie
///      against <see cref="ApplicationUser.SessionVersion"/> in the database.
///   3. Mismatch (a newer login displaced this session) → reject the principal +
///      set the <c>X-Session-Takeover: true</c> response header so the Angular
///      <c>auth.interceptor</c> can show a contextual toast before the logout redirect.
///
/// Impersonation sessions are explicitly exempted: if the target user logs in on
/// their own device, <c>SessionVersion</c> increments — but that must not invalidate
/// the SuperAdmin's impersonation session. The exemption is the <c>isImpersonated</c>
/// check below, not anything in the base class or <c>OnRefreshingPrincipal</c>.
///
/// ⚠️ Deploy note: sessions issued before this feature was deployed will not have the
/// "sv" claim → <see cref="GetSessionVersion"/> returns null → session is rejected once.
/// To allow graceful migration instead, change the null check to return <c>user</c>.
/// </summary>
/// <remarks>
/// <b>The lookup runs in a scope of its own.</b> The check runs inside the cookie handler, before authentication
/// has handed the request its principal, so before <c>DataScopeMiddleware</c> has set the request's data scope. It
/// looks the user up in a child scope of the principal's own instead — the shop its tenant claim names, the
/// platform when it has none — and leaves the request's for the middleware. The user it returns is the one the
/// base class rebuilds the principal from, as before.
/// </remarks>
internal sealed class SessionVersionStampValidator(
    IOptions<SecurityStampValidatorOptions> options,
    SignInManager<ApplicationUser> signInManager,
    ILoggerFactory loggerFactory,
    IHttpContextAccessor httpContextAccessor,
    IDataScopeRunner scopes
) : SecurityStampValidator<ApplicationUser>(options, signInManager, loggerFactory)
{
    protected override Task<ApplicationUser?> VerifySecurityStamp(ClaimsPrincipal? principal)
    {
        if (principal is null)
            return Task.FromResult<ApplicationUser?>(null);

        return principal.GetTenantId() is { } shop
            ? scopes.InShopAsync(shop, services => VerifyAsync(services, principal))
            : scopes.InPlatformAsync(services => VerifyAsync(services, principal));
    }

    private async Task<ApplicationUser?> VerifyAsync(IServiceProvider services, ClaimsPrincipal principal)
    {
        // What the base class does (SignInManager.ValidateSecurityStampAsync), on the child scope's UserManager:
        // finds the user by the NameIdentifier claim and compares the SecurityStamp.
        // Non-null only when the stamp matches (user found + stamp valid).
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.GetUserAsync(principal);
        if (user is null || !await StampMatchesAsync(userManager, user, principal))
            return null; // Stamp mismatch or user not found — base handles the rejection.

        // Impersonated sessions are exempt from SessionVersion validation.
        // The SuperAdmin uses the target user's SessionVersion which they didn't control —
        // if the target user logs in from their own device the version increments, and we
        // must not invalidate the SuperAdmin's impersonation session as a result.
        var isImpersonated = principal.FindFirst(ClaimsPrincipalExtensions.ImpersonatorIdClaimType) is not null;
        if (isImpersonated)
            return user;

        // Security stamp matched. Additionally verify SessionVersion to detect concurrent logins.
        // SessionVersion is incremented by LoginCommandHandler on every successful login,
        // so a cookie issued by an older login will carry a stale "sv" value.
        var cookieSv = principal.GetSessionVersion();

        if (cookieSv is null)
        {
            // No "sv" claim in cookie — this is a pre-feature session (issued before
            // SessionVersion was deployed) or a cookie from an endpoint that doesn't
            // embed the claim. Reject silently without flagging as a takeover, because
            // the user simply needs to re-authenticate — no other device displaced them.
            return null;
        }

        if (user.SessionVersion != cookieSv.Value)
        {
            // Version mismatch — a newer login displaced this session.
            httpContextAccessor.HttpContext?.Response.Headers["X-Session-Takeover"] = "true";
            return null;
        }

        return user;
    }

    /// <summary>Whether the cookie's stamp is the user's — always, for a store that keeps none.</summary>
    private static async Task<bool> StampMatchesAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationUser user,
        ClaimsPrincipal principal
    ) =>
        !userManager.SupportsUserSecurityStamp
        || principal.FindFirstValue(userManager.Options.ClaimsIdentity.SecurityStampClaimType)
            == await userManager.GetSecurityStampAsync(user);
}
