namespace KuyumSmart.Application.Admin.Impersonate;

public sealed class ImpersonateUserCommandValidator : AbstractValidator<ImpersonateUserCommand>
{
    public ImpersonateUserCommandValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0).WithMessage("Geçerli bir kullanıcı ID'si girilmelidir.");
    }
}
