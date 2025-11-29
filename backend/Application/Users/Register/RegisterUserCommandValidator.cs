namespace KuyumSmart.Application.Users.Register;

/// <summary>
/// Validator for RegisterUserCommand.
/// </summary>
public sealed class RegisterUserCommandValidator : AbstractValidator<RegisterUserCommand>
{
    public RegisterUserCommandValidator()
    {
        RuleFor(x => x.StoreName)
            .NotEmpty()
            .WithMessage("Mağaza adı zorunludur.")
            .MaximumLength(200)
            .WithMessage("Mağaza adı 200 karakterden fazla olamaz.");

        RuleFor(x => x.UserName)
            .NotEmpty()
            .WithMessage("Kullanıcı adı zorunludur.")
            .MinimumLength(3)
            .WithMessage("Kullanıcı adı en az 3 karakter olmalıdır.")
            .MaximumLength(50)
            .WithMessage("Kullanıcı adı 50 karakterden fazla olamaz.")
            .Matches("^[a-zA-Z0-9_]+$")
            .WithMessage("Kullanıcı adı yalnızca harf, rakam ve alt çizgi içerebilir.");

        RuleFor(x => x.Email)
            .NotEmpty()
            .WithMessage("E-posta adresi zorunludur.")
            .EmailAddress()
            .WithMessage("Lütfen geçerli bir e-posta adresi girin.")
            .MaximumLength(256)
            .WithMessage("E-posta adresi 256 karakterden fazla olamaz.");

        RuleFor(x => x.Password)
            .NotEmpty()
            .WithMessage("Şifre zorunludur.")
            .MinimumLength(6)
            .WithMessage("Şifre en az 6 karakter olmalıdır.");
    }
}
