using System.Security.Claims;

namespace KuyumSmart.Infrastructure.Authentication;

public static class ClaimsPrincipalExtensions
{
    // Custom claim type for tenant ID.
    public const string TenantIdClaimType = "tenant_id";

    // Custom claim type for store ID (StoreStaff / StockOfficer roles only).
    public const string StoreIdClaimType = "store_id";

    // Custom claim type for impersonator ID (SuperAdmin impersonating a user).
    public const string ImpersonatorIdClaimType = "impersonator_id";

    // Custom claim type for concurrent-session version counter.
    // Short name to keep cookie payload small.
    public const string SessionVersionClaimType = "sv";

    /// <summary>The price screen a TV's cookie was issued for. Only ever on a screen's principal.</summary>
    public const string PriceScreenIdClaimType = "screen_id";

    // C# 14 extension block — replaces individual `this ClaimsPrincipal` methods
    extension(ClaimsPrincipal user) // NOSONAR — S1144 false positive: compiler generates a private type for the extension receiver; SonarQube does not yet support C# 14 extension block syntax
    {
        public int? GetUserId() => NumericClaim(user, ClaimTypes.NameIdentifier);

        public string? GetUserName() => user.FindFirstValue(ClaimTypes.Name);

        public string? GetEmail() => user.FindFirstValue(ClaimTypes.Email);

        public string? GetFirstName() => user.FindFirstValue(ClaimTypes.GivenName);

        public string? GetLastName() => user.FindFirstValue(ClaimTypes.Surname);

        public string? GetPhoneNumber() => user.FindFirstValue(ClaimTypes.MobilePhone);

        public IEnumerable<string> GetRoles() => user.FindAll(ClaimTypes.Role).Select(c => c.Value);

        public bool IsAuthenticated() => user.Identity?.IsAuthenticated ?? false;

        /// <summary>
        /// Gets the tenant ID from the user's claims.
        /// Returns null for SuperAdmin users who don't belong to a specific tenant.
        /// </summary>
        public int? GetTenantId() => NumericClaim(user, TenantIdClaimType);

        public bool IsSuperAdmin() => user.IsInRole(Roles.SuperAdmin);

        public bool IsTenantAdmin() => user.IsInRole(Roles.TenantAdmin);

        public bool IsStoreStaff() => user.IsInRole(Roles.StoreStaff);

        public bool IsStockOfficer() => user.IsInRole(Roles.StockOfficer);

        /// <summary>
        /// Gets the store ID from the user's claims.
        /// Returns null for TenantAdmin and SuperAdmin (no store restriction).
        /// </summary>
        public int? GetStoreId() => NumericClaim(user, StoreIdClaimType);

        /// <summary>
        /// Gets the impersonator ID if this session is an impersonation.
        /// Returns null for regular (non-impersonated) sessions.
        /// </summary>
        public int? GetImpersonatorId() => NumericClaim(user, ImpersonatorIdClaimType);

        /// <summary>The price screen this principal is, or <c>null</c> for anyone who is not a TV.</summary>
        public int? GetPriceScreenId() => NumericClaim(user, PriceScreenIdClaimType);

        /// <summary>
        /// Checks if the current session is an impersonation session.
        /// </summary>
        public bool IsImpersonating() => user.GetImpersonatorId() is not null;

        /// <summary>
        /// Gets the session version from the auth cookie ("sv" claim).
        /// Returns null when the claim is absent (e.g., tokens issued before this feature).
        /// </summary>
        public long? GetSessionVersion()
        {
            var claim = user.FindFirstValue(SessionVersionClaimType);
            return claim is not null && long.TryParse(claim, out var v) ? v : null;
        }
    }

    /// <summary>A claim read as a number, or <c>null</c> when it is missing or not one.</summary>
    private static int? NumericClaim(ClaimsPrincipal user, string type) =>
        int.TryParse(user.FindFirstValue(type), out var value) ? value : null;
}
