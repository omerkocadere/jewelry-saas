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

    /// <summary>
    /// Full name of the SuperAdmin who initiated the impersonation.
    /// Null when the session is not an impersonation.
    /// </summary>
    public string? ImpersonatorName { get; init; }

    /// <summary>
    /// User's explicitly chosen display language. <c>null</c> means no preference saved
    /// — frontend falls back to browser language, then to English.
    /// </summary>
    public string? PreferredLanguage { get; init; }

    /// <summary>
    /// The tenant's preferred display currency.
    /// Sourced from <see cref="DisplayCurrency"/> set on the tenant.
    /// Defaults to <see cref="DisplayCurrency.TRY"/> for SuperAdmin or unauthenticated access.
    /// </summary>
    public DisplayCurrency PreferredCurrency { get; init; } = DisplayCurrency.TRY;
}
