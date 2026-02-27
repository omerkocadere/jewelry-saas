namespace KuyumSmart.Application.Users.Update;

public sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.UserId).NotEmpty().WithName(_ => localizer["PropertyName.UserId"]);

        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(50).WithName(_ => localizer["PropertyName.FirstName"]);

        RuleFor(x => x.LastName).NotEmpty().MaximumLength(50).WithName(_ => localizer["PropertyName.LastName"]);

        RuleFor(x => x.PhoneNumber)
            .MaximumLength(15)
            .When(x => !string.IsNullOrEmpty(x.PhoneNumber))
            .WithName(_ => localizer["PropertyName.PhoneNumber"]);

        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(50)
            .WithName(_ => localizer["PropertyName.Email"]);

        RuleFor(x => x.Role)
            .NotEmpty()
            .Must(role => role == Roles.TenantAdmin || role == Roles.TenantStaff)
            .WithMessage(_ => localizer.Format("Validation.User.Role.Invalid", Roles.TenantAdmin, Roles.TenantStaff))
            .WithName(_ => localizer["PropertyName.Role"]);
    }
}
