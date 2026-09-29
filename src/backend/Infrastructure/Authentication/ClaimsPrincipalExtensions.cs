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
        public int? GetUserId()
        {
            var claim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            return claim is not null && int.TryParse(claim, out var id) ? id : null;
        }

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
        public int? GetTenantId()
        {
            var claim = user.FindFirstValue(TenantIdClaimType);
            return claim is not null && int.TryParse(claim, out var id) ? id : null;
        }

        public bool IsSuperAdmin() => user.IsInRole(Roles.SuperAdmin);

        public bool IsTenantAdmin() => user.IsInRole(Roles.TenantAdmin);

        public bool IsStoreStaff() => user.IsInRole(Roles.StoreStaff);

        public bool IsStockOfficer() => user.IsInRole(Roles.StockOfficer);

        /// <summary>
        /// Gets the store ID from the user's claims.
        /// Returns null for TenantAdmin and SuperAdmin (no store restriction).
        /// </summary>
        public int? GetStoreId()
        {
            var claim = user.FindFirstValue(StoreIdClaimType);
            return claim is not null && int.TryParse(claim, out var id) ? id : null;
        }

        /// <summary>
        /// Gets the impersonator ID if this session is an impersonation.
        /// Returns null for regular (non-impersonated) sessions.
        /// </summary>
        public int? GetImpersonatorId()
        {
            var claim = user.FindFirstValue(ImpersonatorIdClaimType);
            return claim is not null && int.TryParse(claim, out var id) ? id : null;
        }

        /// <summary>The price screen this principal is, or <c>null</c> for anyone who is not a TV.</summary>
        public int? GetPriceScreenId()
        {
            var claim = user.FindFirstValue(PriceScreenIdClaimType);
            return claim is not null && int.TryParse(claim, out var id) ? id : null;
        }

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
}
