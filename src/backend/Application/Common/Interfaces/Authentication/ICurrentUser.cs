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
    IEnumerable<string> Roles { get; }
    bool IsAuthenticated { get; }

    /// <summary>
    /// The tenant ID the user belongs to.
    /// Null for SuperAdmin users who don't belong to a specific tenant.
    /// </summary>
    int? TenantId { get; }

    /// <summary>
    /// The tenant name the user belongs to.
    /// Null for SuperAdmin users who don't belong to a specific tenant.
    /// </summary>
    string? TenantName { get; }

    /// <summary>
    /// Whether the current user is a SuperAdmin with full system access.
    /// </summary>
    bool IsSuperAdmin { get; }
}
