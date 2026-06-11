namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>
/// Represents the currently authenticated user.
/// </summary>
public interface ICurrentUser
{
    int? UserId { get; }
    string? UserName { get; }
    string? Email { get; }
    string? FirstName { get; }
    string? LastName { get; }
    string? PhoneNumber { get; }

    IEnumerable<string> Roles { get; }
    bool IsAuthenticated { get; }
    bool IsTenantAdmin { get; }
    bool IsSuperAdmin { get; }
    bool IsStoreStaff { get; }
    bool IsStockOfficer { get; }
    bool IsAnyAdmin => IsTenantAdmin || IsSuperAdmin;

    /// <summary>Full display name, trimmed. Empty string if both names are absent.</summary>
    string FullName => $"{FirstName} {LastName}".Trim();

    /// <summary>
    /// The tenant ID the user belongs to.
    /// Null for SuperAdmin users who don't belong to a specific tenant.
    /// </summary>
    int? TenantId { get; }

    /// <summary>
    /// The store this user is bound to.
    /// Only set for StoreStaff and StockOfficer roles. Null for TenantAdmin and SuperAdmin.
    /// </summary>
    int? StoreId { get; }

    /// <summary>
    /// The impersonator's user ID if this is an impersonated session; otherwise null.
    /// Set via impersonator_id claim embedded during impersonation cookie swap.
    /// </summary>
    int? ImpersonatorId { get; }
}
