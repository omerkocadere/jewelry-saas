using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.Common;

/// <summary>
/// Base interface for user entities.
/// Used in Domain layer for navigation properties without referencing Identity.
/// </summary>
/// <remarks>
/// <para>
/// This interface exists to allow Domain entities to have navigation properties
/// to users without creating a dependency on ASP.NET Core Identity.
/// The ApplicationUser in Infrastructure implements this interface.
/// </para>
/// <para>
/// It extends <see cref="ISoftDeletable"/> because a user is never removed, only flagged — and an
/// audit trail that cannot name whoever did the thing is not an audit trail. Carrying the flag on
/// the contract is what lets <c>Users.WithDeleted()</c> bind, so the single place allowed to lift
/// the soft-delete filter (<c>UserNameExtensions.ResolveAsync</c>) can still resolve a leaver's name.
/// </para>
/// </remarks>
public interface IUser : ISoftDeletable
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
