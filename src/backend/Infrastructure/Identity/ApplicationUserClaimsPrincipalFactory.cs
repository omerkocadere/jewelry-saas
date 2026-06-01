using System.Globalization;
using System.Security.Claims;
using KuyumSmart.Infrastructure.Authentication;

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
        // old: return await base.GenerateClaimsAsync(user);
        // // Get base claims from Identity (NameIdentifier, Name, Email, SecurityStamp, Role)
        // var identity = await base.GenerateClaimsAsync(user);
        // new: manually generate claims to skip RoleManager queries — KuyumSmart doesn't use AspNetRoleClaims, so those queries are pure overhead.
        // Manually reproduce base.GenerateClaimsAsync but skip RoleManager.FindByNameAsync
        // and RoleManager.GetClaimsAsync — KuyumSmart never uses AspNetRoleClaims, so those
        // two queries are pure overhead. This saves 2 DB round-trips per stamp validation tick.
        var identity = new ClaimsIdentity(
            "Identity.Application",
            Options.ClaimsIdentity.UserNameClaimType,
            Options.ClaimsIdentity.RoleClaimType
        );

        identity.AddClaim(new Claim(Options.ClaimsIdentity.UserIdClaimType, user.Id.ToString()));
        identity.AddClaim(new Claim(Options.ClaimsIdentity.UserNameClaimType, user.UserName!));

        if (UserManager.SupportsUserSecurityStamp)
            identity.AddClaim(
                new Claim(Options.ClaimsIdentity.SecurityStampClaimType, await UserManager.GetSecurityStampAsync(user))
            );

        if (UserManager.SupportsUserClaim)
            identity.AddClaims(await UserManager.GetClaimsAsync(user));

        // Roles are loaded outside the conditional so we can reference them for the store_id gate below.
        IList<string> roles = [];
        if (UserManager.SupportsUserRole)
        {
            roles = await UserManager.GetRolesAsync(user);
            foreach (var roleName in roles)
                identity.AddClaim(new Claim(Options.ClaimsIdentity.RoleClaimType, roleName));
        }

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

        // Emit store_id claim only for store-bound roles (StoreStaff / StockOfficer).
        // Gating on role prevents stale/legacy StoreId on TenantAdmin or SuperAdmin from
        // accidentally creating an unintended store restriction client-side (defense-in-depth).
        if (user.StoreId.HasValue && (roles.Contains(Roles.StoreStaff) || roles.Contains(Roles.StockOfficer)))
        {
            identity.AddClaim(new Claim(ClaimsPrincipalExtensions.StoreIdClaimType, user.StoreId.Value.ToString()));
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
