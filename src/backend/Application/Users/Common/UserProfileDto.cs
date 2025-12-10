namespace KuyumSmart.Application.Users.Common;

/// <summary>
/// User profile information returned from /api/users/profile endpoint.
/// Contains user details and roles for frontend session management.
/// </summary>
public sealed record UserProfileDto
{
    public required int Id { get; init; }
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string FullName { get; init; }
    public required string TenantName { get; init; }
    public required bool IsEmailConfirmed { get; init; }
    public required IReadOnlyList<string> Roles { get; init; }
    public DateTimeOffset? LastLoginAt { get; init; }
}
