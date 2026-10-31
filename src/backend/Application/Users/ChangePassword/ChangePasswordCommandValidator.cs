namespace KuyumSmart.Application.Users.ChangePassword;

public sealed class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    /// <summary>The longest password <c>LoginCommandValidator</c> accepts; a longer one could never sign in.</summary>
    private const int LongestPassword = 256;

    public ChangePasswordCommandValidator(ILocalizer localizer)
    {
        // Matched, not authored: no length floor, or a password set before the six-character policy could never be
        // replaced from the screen that replaces it.
        RuleFor(x => x.CurrentPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(localizer["Validation.Password.Required"])
            .MaximumLength(LongestPassword)
            .WithName(localizer["PropertyName.CurrentPassword"]);

        // One message at a time: an empty password is missing, not also short.
        RuleFor(x => x.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(localizer["Validation.Password.Required"])
            .MinimumLength(6)
            .WithMessage(localizer.Format("Validation.Password.MinLength", 6))
            .MaximumLength(LongestPassword)
            .WithName(localizer["PropertyName.NewPassword"]);
    }
}
