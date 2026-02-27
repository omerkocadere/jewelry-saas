namespace KuyumSmart.Application.Users.Register;

/// <summary>
/// Validator for RegisterUserCommand.
/// </summary>
public sealed class RegisterUserCommandValidator : AbstractValidator<RegisterUserCommand>
{
    public RegisterUserCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.StoreName).NotEmpty().MaximumLength(200).WithName(_ => localizer["PropertyName.StoreName"]);

        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(256)
            .WithName(_ => localizer["PropertyName.Email"]);

        RuleFor(x => x.Password).NotEmpty().MinimumLength(6).WithName(_ => localizer["PropertyName.Password"]);
    }
}
