using KuyumSmart.Infrastructure.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Identity;

/// <summary>
/// Localized ASP.NET Core Identity error describer.
/// Resolves messages from <c>SharedErrors.{culture}.json</c> via <see cref="IStringLocalizer{SharedErrors}"/>.
/// The current culture is set by <c>UseRequestLocalization</c> middleware from the <c>Accept-Language</c> header.
/// Uses <c>localizer["key"]</c> and <c>localizer["key", args]</c> directly — the same pattern as
/// <see cref="ErrorLocalizer"/> and <see cref="ValidationLocalizer"/> — for consistency across the codebase.
/// </summary>
public sealed class LocalizedIdentityErrorDescriber(IStringLocalizer<SharedErrors> localizer) : IdentityErrorDescriber
{
    public override IdentityError DuplicateEmail(string email) =>
        new() { Code = nameof(DuplicateEmail), Description = localizer["Identity.DuplicateEmail", email] };

    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = localizer["Identity.DuplicateUserName", userName] };

    public override IdentityError InvalidEmail(string? email) =>
        new() { Code = nameof(InvalidEmail), Description = localizer["Identity.InvalidEmail", email ?? string.Empty] };

    public override IdentityError InvalidUserName(string? userName) =>
        new()
        {
            Code = nameof(InvalidUserName),
            Description = localizer["Identity.InvalidUserName", userName ?? string.Empty],
        };

    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = localizer["Identity.PasswordTooShort", length] };

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        new()
        {
            Code = nameof(PasswordRequiresNonAlphanumeric),
            Description = localizer["Identity.PasswordRequiresNonAlphanumeric"],
        };

    public override IdentityError PasswordRequiresDigit() =>
        new() { Code = nameof(PasswordRequiresDigit), Description = localizer["Identity.PasswordRequiresDigit"] };

    public override IdentityError PasswordRequiresLower() =>
        new() { Code = nameof(PasswordRequiresLower), Description = localizer["Identity.PasswordRequiresLower"] };

    public override IdentityError PasswordRequiresUpper() =>
        new() { Code = nameof(PasswordRequiresUpper), Description = localizer["Identity.PasswordRequiresUpper"] };

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        new()
        {
            Code = nameof(PasswordRequiresUniqueChars),
            Description = localizer["Identity.PasswordRequiresUniqueChars", uniqueChars],
        };

    public override IdentityError PasswordMismatch() =>
        new() { Code = nameof(PasswordMismatch), Description = localizer["Identity.PasswordMismatch"] };

    public override IdentityError InvalidToken() =>
        new() { Code = nameof(InvalidToken), Description = localizer["Identity.InvalidToken"] };

    public override IdentityError RecoveryCodeRedemptionFailed() =>
        new()
        {
            Code = nameof(RecoveryCodeRedemptionFailed),
            Description = localizer["Identity.RecoveryCodeRedemptionFailed"],
        };

    public override IdentityError LoginAlreadyAssociated() =>
        new() { Code = nameof(LoginAlreadyAssociated), Description = localizer["Identity.LoginAlreadyAssociated"] };

    public override IdentityError UserAlreadyHasPassword() =>
        new() { Code = nameof(UserAlreadyHasPassword), Description = localizer["Identity.UserAlreadyHasPassword"] };

    public override IdentityError UserAlreadyInRole(string role) =>
        new() { Code = nameof(UserAlreadyInRole), Description = localizer["Identity.UserAlreadyInRole", role] };

    public override IdentityError UserNotInRole(string role) =>
        new() { Code = nameof(UserNotInRole), Description = localizer["Identity.UserNotInRole", role] };

    public override IdentityError UserLockoutNotEnabled() =>
        new() { Code = nameof(UserLockoutNotEnabled), Description = localizer["Identity.UserLockoutNotEnabled"] };

    public override IdentityError ConcurrencyFailure() =>
        new() { Code = nameof(ConcurrencyFailure), Description = localizer["Identity.ConcurrencyFailure"] };

    public override IdentityError DefaultError() =>
        new() { Code = nameof(DefaultError), Description = localizer["Identity.DefaultError"] };

    public override IdentityError DuplicateRoleName(string role) =>
        new() { Code = nameof(DuplicateRoleName), Description = localizer["Identity.DuplicateRoleName", role] };

    public override IdentityError InvalidRoleName(string? role) =>
        new()
        {
            Code = nameof(InvalidRoleName),
            Description = localizer["Identity.InvalidRoleName", role ?? string.Empty],
        };
}
