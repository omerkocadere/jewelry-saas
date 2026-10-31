using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Common;

/// <summary>The rule on a password being set, for every command that sets one (<see cref="PasswordRules"/>).</summary>
public static class PasswordRuleBuilder
{
    /// <summary>
    /// A password the caller is authoring: required, at least <see cref="PasswordRules.MinLength"/> characters and at
    /// most <see cref="PasswordRules.MaxLength"/>, the longest the login accepts. One message at a time: an empty
    /// password is missing, not also short.
    /// </summary>
    public static IRuleBuilderOptions<T, string> NewPassword<T>(this IRuleBuilderInitial<T, string> rule, ILocalizer localizer) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(localizer["Validation.Password.Required"])
            .MinimumLength(PasswordRules.MinLength)
            .WithMessage(localizer.Format("Validation.Password.MinLength", PasswordRules.MinLength))
            .MaximumLength(PasswordRules.MaxLength)
            .WithMessage(localizer.Format("Validation.Password.MaxLength", PasswordRules.MaxLength));
}
