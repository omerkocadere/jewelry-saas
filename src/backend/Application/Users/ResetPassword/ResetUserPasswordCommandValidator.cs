namespace KuyumSmart.Application.Users.ResetPassword;

public sealed class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.UserId).NotEmpty().WithName(_ => localizer["PropertyName.UserId"]);

        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(6).WithName(_ => localizer["PropertyName.NewPassword"]);
    }
}
