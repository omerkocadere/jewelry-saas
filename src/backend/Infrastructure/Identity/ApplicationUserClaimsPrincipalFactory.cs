using System.Globalization;
using System.Security.Claims;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Custom claims factory that adds additional claims to the user's ClaimsPrincipal.
/// These claims are included in the authentication cookie.
///
/// Default Identity claims: NameIdentifier, Name, Email, SecurityStamp, Role
/// Added by this factory: GivenName (FirstName), Surname (LastName), TenantId
/// </summary>
public class ApplicationUserClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    IOptions<IdentityOptions> options
) : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<int>>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        // Get base claims from Identity (NameIdentifier, Name, Email, SecurityStamp, Role)
        var identity = await base.GenerateClaimsAsync(user);

        // Add custom claims (not included by default Identity)
        if (!string.IsNullOrWhiteSpace(user.FirstName))
        {
            identity.AddClaim(new Claim(ClaimTypes.GivenName, user.FirstName));
        }

        if (!string.IsNullOrWhiteSpace(user.LastName))
        {
            identity.AddClaim(new Claim(ClaimTypes.Surname, user.LastName));
        }

        if (!string.IsNullOrWhiteSpace(user.PhoneNumber))
        {
            identity.AddClaim(new Claim(ClaimTypes.MobilePhone, user.PhoneNumber));
        }

        // Add tenant ID claim for TenantAdmin users.
        // PreferredCurrency is intentionally NOT stored in the cookie — it is a mutable
        // tenant setting that must reflect immediately after a currency change. Query handlers
        // read it fresh from the DB (one lightweight SELECT per request).
        if (user.TenantId.HasValue)
        {
            identity.AddClaim(new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, user.TenantId.Value.ToString()));
        }

        // Concurrent-session version: embedded in the cookie so SessionVersionStampValidator
        // can compare this claim against ApplicationUser.SessionVersion in the DB on every
        // validation interval to detect sessions displaced by a newer login.
        identity.AddClaim(
            new Claim(
                ClaimsPrincipalExtensions.SessionVersionClaimType,
                user.SessionVersion.ToString(CultureInfo.InvariantCulture)
            )
        );

        return identity;
    }
}
