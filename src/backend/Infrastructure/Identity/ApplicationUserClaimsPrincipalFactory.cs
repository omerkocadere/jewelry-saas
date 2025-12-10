using System.Security.Claims;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Custom claims factory that adds additional claims to the user's ClaimsPrincipal.
/// These claims are included in the JWT bearer token.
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

        // Add tenant ID claim (null for SuperAdmin users)
        if (user.TenantId.HasValue)
        {
            identity.AddClaim(new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, user.TenantId.Value.ToString()));

            // Add tenant name if tenant is loaded
            if (user.Tenant is not null)
            {
                identity.AddClaim(new Claim(ClaimsPrincipalExtensions.TenantNameClaimType, user.Tenant.Name));
            }
        }

        return identity;
    }
}
