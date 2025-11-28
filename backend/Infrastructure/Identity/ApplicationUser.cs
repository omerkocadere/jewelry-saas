using KuyumSmart.Domain.Common;
using Microsoft.AspNetCore.Identity;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Custom user entity extending IdentityUser with additional properties.
/// Uses int as the primary key type for consistency with existing database schema.
/// Implements IUser to allow Domain entities to reference users without Identity dependency.
/// </summary>
public class ApplicationUser : IdentityUser<int>, IUser
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public DateTimeOffset? LastLoginAt { get; set; }

    // Audit properties (manual implementation, not interface)
    public DateTimeOffset Created { get; set; }
    public int? CreatedBy { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public int? LastModifiedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public int? DeletedBy { get; set; }

    /// <summary>
    /// Refresh token for JWT authentication.
    /// Stored securely and used to issue new access tokens.
    /// </summary>
    public string? RefreshToken { get; set; }

    /// <summary>
    /// Expiration time of the current refresh token.
    /// </summary>
    public DateTimeOffset? RefreshTokenExpiryTime { get; set; }
}
