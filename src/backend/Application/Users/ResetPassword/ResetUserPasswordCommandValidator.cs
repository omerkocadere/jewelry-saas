using KuyumSmart.Application.Users.Common;

namespace KuyumSmart.Application.Users.ResetPassword;

public sealed class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.UserId).NotEmpty().WithName(localizer["PropertyName.UserId"]);

        RuleFor(x => x.NewPassword).NewPassword(localizer).WithName(localizer["PropertyName.NewPassword"]);
    }
}
