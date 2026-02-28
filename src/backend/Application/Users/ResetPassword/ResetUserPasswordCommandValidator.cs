namespace KuyumSmart.Application.Users.ResetPassword;

public sealed class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.UserId).NotEmpty().WithName(localizer["PropertyName.UserId"]);

        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .WithMessage(localizer["Validation.Password.Required"])
            .MinimumLength(6)
            .WithMessage(localizer.Format("Validation.Password.MinLength", 6))
            .WithName(localizer["PropertyName.NewPassword"]);
    }
}
