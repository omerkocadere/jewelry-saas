namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Kill switch for anonymous self-service registration (user decision, 2026-07-22: onboarding is
/// sales-led — tenants are provisioned by SuperAdmin via POST /api/Tenants). The register
/// endpoint and its pipeline (Turnstile, rate limit, frontend page) stay in place so flipping
/// <see cref="Enabled"/> reopens public sign-up without code changes.
/// </summary>
public sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    /// <summary>Master switch — off makes POST /api/Users/register return 403 Registration Disabled.</summary>
    public bool Enabled { get; init; }
}
