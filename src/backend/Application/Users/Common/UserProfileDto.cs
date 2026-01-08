namespace KuyumSmart.Application.Users.Common;

public sealed record UserProfileDto
{
    public required int Id { get; init; }
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string FullName { get; init; }
    public string? PhoneNumber { get; init; }
    public required IReadOnlyList<string> Roles { get; init; }
    public DateTimeOffset? LastLoginAt { get; init; }
}
