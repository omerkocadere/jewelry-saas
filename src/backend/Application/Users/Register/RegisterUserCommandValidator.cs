namespace KuyumSmart.Application.Users.Register;

/// <summary>
/// Validator for RegisterUserCommand.
/// </summary>
public sealed class RegisterUserCommandValidator : AbstractValidator<RegisterUserCommand>
{
    public RegisterUserCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantName).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.TenantName"]);

        RuleFor(x => x.StoreName).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.StoreName"]);

        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256).WithName(localizer["PropertyName.Email"]);

        RuleFor(x => x.Password).NotEmpty().MinimumLength(6).WithName(localizer["PropertyName.Password"]);

        RuleFor(x => x.PreferredCurrency)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .Must(c => c != DisplayCurrency.None)
            .WithName(localizer["PropertyName.PreferredCurrency"]);
    }
}
