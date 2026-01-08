namespace KuyumSmart.Application.Users.Update;

public sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();

        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(50);

        RuleFor(x => x.LastName).NotEmpty().MaximumLength(50);

        RuleFor(x => x.PhoneNumber).MaximumLength(50).When(x => !string.IsNullOrEmpty(x.PhoneNumber));

        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(50);

        RuleFor(x => x.Role)
            .NotEmpty()
            .Must(role => role == Roles.TenantAdmin || role == Roles.TenantStaff)
            .WithMessage($"Role must be '{Roles.TenantAdmin}' or '{Roles.TenantStaff}'.");
    }
}
