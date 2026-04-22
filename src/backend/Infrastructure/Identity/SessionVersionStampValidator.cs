using System.Security.Claims;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Extends the default <see cref="SecurityStampValidator{TUser}"/> to also validate the
/// SessionVersion claim on every security-stamp check interval.
///
/// How it works:
///   1. Base class checks the SecurityStamp against the DB (every ValidationInterval).
///   2. If the stamp matches, we additionally compare the "sv" claim in the cookie
///      against <see cref="ApplicationUser.SessionVersion"/> in the database.
///   3. Mismatch (a newer login displaced this session) → reject the principal +
///      set the <c>X-Session-Takeover: true</c> response header so the Angular
///      <c>auth.interceptor</c> can show a contextual toast before the logout redirect.
///
/// Impersonation sessions bypass the SessionVersion check in the base's
/// <see cref="VerifySecurityStamp"/> (not applicable here — impersonated sessions
/// have the target user's claims including "sv", but that's fine because the
/// impersonation guard in <see cref="IdentityServiceExtensions.OnRefreshingPrincipal"/>
/// only protects claim preservation, not rejection).
///
/// ⚠️ Deploy note: sessions issued before this feature was deployed will not have the
/// "sv" claim → <see cref="GetSessionVersion"/> returns null → session is rejected once.
/// To allow graceful migration instead, change the null check to return <c>user</c>.
/// </summary>
internal sealed class SessionVersionStampValidator(
    IOptions<SecurityStampValidatorOptions> options,
    SignInManager<ApplicationUser> signInManager,
    ILoggerFactory loggerFactory,
    IHttpContextAccessor httpContextAccessor
) : SecurityStampValidator<ApplicationUser>(options, signInManager, loggerFactory)
{
    protected override async Task<ApplicationUser?> VerifySecurityStamp(ClaimsPrincipal? principal)
    {
        // Base: finds user by NameIdentifier claim and compares the SecurityStamp.
        // Returns non-null only when the stamp matches (user found + stamp valid).
        var user = await base.VerifySecurityStamp(principal);
        if (user is null)
            return null; // Stamp mismatch or user not found — base handles the rejection.

        // Impersonated sessions are exempt from SessionVersion validation.
        // The SuperAdmin uses the target user's SessionVersion which they didn't control —
        // if the target user logs in from their own device the version increments, and we
        // must not invalidate the SuperAdmin's impersonation session as a result.
        var isImpersonated = principal?.FindFirst(ClaimsPrincipalExtensions.ImpersonatorIdClaimType) is not null;
        if (isImpersonated)
            return user;

        // Security stamp matched. Additionally verify SessionVersion to detect concurrent logins.
        // SessionVersion is incremented by LoginCommandHandler on every successful login,
        // so a cookie issued by an older login will carry a stale "sv" value.
        var cookieSv = principal?.GetSessionVersion();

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
}
