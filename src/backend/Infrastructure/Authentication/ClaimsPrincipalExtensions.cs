using System.Security.Claims;

namespace KuyumSmart.Infrastructure.Authentication;

public static class ClaimsPrincipalExtensions
{
    // Custom claim type for tenant ID.
    public const string TenantIdClaimType = "tenant_id";

    // Custom claim type for tenant name.
    public const string TenantNameClaimType = "tenant_name";

    public static int? GetUserId(this ClaimsPrincipal user)
    {
        var userIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return userIdClaim != null && int.TryParse(userIdClaim, out var userId) ? userId : null;
    }

    public static string? GetUserName(this ClaimsPrincipal user)
    {
        return user.FindFirstValue(ClaimTypes.Name);
    }

    public static string? GetEmail(this ClaimsPrincipal user)
    {
        return user.FindFirstValue(ClaimTypes.Email);
    }

    public static string? GetFirstName(this ClaimsPrincipal user)
    {
        return user.FindFirstValue(ClaimTypes.GivenName);
    }

    public static string? GetLastName(this ClaimsPrincipal user)
    {
        return user.FindFirstValue(ClaimTypes.Surname);
    }

    public static IEnumerable<string> GetRoles(this ClaimsPrincipal user)
    {
        return user.FindAll(ClaimTypes.Role).Select(c => c.Value);
    }

    public static bool IsAuthenticated(this ClaimsPrincipal user)
    {
        return user.Identity?.IsAuthenticated ?? false;
    }

    /// <summary>
    /// Gets the tenant ID from the user's claims.
    /// Returns null for SuperAdmin users who don't belong to a specific tenant.
    /// </summary>
    public static int? GetTenantId(this ClaimsPrincipal user)
    {
        var tenantIdClaim = user.FindFirstValue(TenantIdClaimType);
        return tenantIdClaim != null && int.TryParse(tenantIdClaim, out var tenantId) ? tenantId : null;
    }

    /// <summary>
    /// Gets the tenant name from the user's claims.
    /// Returns null for SuperAdmin users who don't belong to a specific tenant.
    /// </summary>
    public static string? GetTenantName(this ClaimsPrincipal user)
    {
        return user.FindFirstValue(TenantNameClaimType);
    }

    /// <summary>
    /// Checks if the user has the SuperAdmin role.
    /// </summary>
    public static bool IsSuperAdmin(this ClaimsPrincipal user)
    {
        return user.IsInRole(Roles.SuperAdmin);
    }
}
