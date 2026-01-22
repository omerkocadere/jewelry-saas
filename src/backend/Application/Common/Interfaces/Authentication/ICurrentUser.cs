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

    /// <summary>
    /// The tenant ID the user belongs to.
    /// Null for SuperAdmin users who don't belong to a specific tenant.
    /// </summary>
    int? TenantId { get; }
}
