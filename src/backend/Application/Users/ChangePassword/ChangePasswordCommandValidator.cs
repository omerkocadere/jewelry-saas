using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.ChangePassword;

public sealed class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator(ILocalizer localizer)
    {
        // Matched, not authored: the login's ceiling but no floor, or a password set before the six-character policy
        // could never be replaced from the screen that replaces it.
        RuleFor(x => x.CurrentPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(localizer["Validation.Password.Required"])
            .MaximumLength(PasswordRules.MaxLength)
            .WithName(localizer["PropertyName.CurrentPassword"]);

        RuleFor(x => x.NewPassword).NewPassword(localizer).WithName(localizer["PropertyName.NewPassword"]);
    }
}
