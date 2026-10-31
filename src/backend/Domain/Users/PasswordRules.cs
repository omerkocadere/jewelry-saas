namespace KuyumSmart.Domain.Users;

/// <summary>
/// The one rule for a password the app sets, whoever sets it: a new account, a registration, a tenant's first admin, a
/// SuperAdmin, an admin's reset and the owner's own change.
/// </summary>
/// <remarks>
/// <para><b>The ceiling is the login's.</b> <c>LoginCommandValidator</c> refuses a longer password, so one set past it
/// could never be used: the account would be locked out by its own password.</para>
/// <para><b>The floor is Identity's</b> (<c>RequiredLength</c> in <c>IdentityServiceExtensions</c>); complexity rules are
/// off there on purpose. The Angular twin is <c>newPassword()</c> in <c>shared/forms/validators.ts</c>.</para>
/// </remarks>
public static class PasswordRules
{
    /// <summary>Shortest password the app sets.</summary>
    public const int MinLength = 6;

    /// <summary>Longest password the login accepts, so the longest the app sets.</summary>
    public const int MaxLength = 256;
}
