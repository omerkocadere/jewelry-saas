using FluentValidation;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Login;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);

        // The ceiling every password the app sets is held to (PasswordRules); no floor, since a password set before the
        // policy still signs in.
        RuleFor(x => x.Password).NotEmpty().MaximumLength(PasswordRules.MaxLength);
    }
}
