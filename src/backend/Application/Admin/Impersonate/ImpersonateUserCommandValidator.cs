namespace KuyumSmart.Application.Admin.Impersonate;

public sealed class ImpersonateUserCommandValidator : AbstractValidator<ImpersonateUserCommand>
{
    public ImpersonateUserCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.UserId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.User.Id.Invalid"])
            .WithName(_ => localizer["PropertyName.UserId"]);
    }
}
