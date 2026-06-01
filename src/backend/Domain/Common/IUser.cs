using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Common;

/// <summary>
/// Base interface for user entities.
/// Used in Domain layer for navigation properties without referencing Identity.
/// </summary>
/// <remarks>
/// This interface exists to allow Domain entities to have navigation properties
/// to users without creating a dependency on ASP.NET Core Identity.
/// The ApplicationUser in Infrastructure implements this interface.
/// </remarks>
public interface IUser
{
    int Id { get; set; }
    string? UserName { get; set; }
    string? Email { get; set; }
    string? NormalizedEmail { get; }
    string FirstName { get; set; }
    string LastName { get; set; }
    string? PhoneNumber { get; set; }
    int? TenantId { get; set; }
    int? StoreId { get; set; }
    DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>
    /// The tenant this user belongs to. Null for SuperAdmin users.
    /// </summary>
    Tenant? Tenant { get; }
}
