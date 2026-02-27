namespace KuyumSmart.Application.Users.Common;

public sealed record UserProfileDto
{
    public required int Id { get; init; }
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string FullName { get; init; }
    public string? PhoneNumber { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
    public DateTimeOffset? LastLoginAt { get; init; }

    // Tenant context
    public int? TenantId { get; init; }
    public string? TenantName { get; init; }

    /// <summary>
    /// True when the current session is an impersonation (SuperAdmin acting as this user).
    /// Frontend uses this to show the impersonation banner without sessionStorage.
    /// </summary>
    public bool IsImpersonating { get; init; }
}
