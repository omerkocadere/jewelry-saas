using KuyumSmart.Application.Users.Common;

namespace KuyumSmart.Application.Users.Create;

public sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(50).WithName(localizer["PropertyName.Email"]);

        RuleFor(x => x.Password).NewPassword(localizer).WithName(localizer["PropertyName.Password"]);

        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.FirstName"]);

        RuleFor(x => x.LastName).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.LastName"]);

        RuleFor(x => x.PhoneNumber)
            .MaximumLength(15)
            .When(x => !string.IsNullOrEmpty(x.PhoneNumber))
            .WithName(localizer["PropertyName.PhoneNumber"]);

        RuleFor(x => x.Role)
            .NotEmpty()
            .Must(role => role == Roles.TenantAdmin || role == Roles.StoreStaff || role == Roles.StockOfficer)
            .WithMessage(
                localizer.Format(
                    "Validation.User.Role.Invalid",
                    string.Join(", ", Roles.TenantAdmin, Roles.StoreStaff, Roles.StockOfficer)
                )
            )
            .WithName(localizer["PropertyName.Role"]);

        When(
            x => x.Role == Roles.StoreStaff || x.Role == Roles.StockOfficer,
            () =>
                RuleFor(x => x.StoreId)
                    .NotNull()
                    .WithMessage(localizer["Validation.User.StoreId.Required"])
                    .WithName(localizer["PropertyName.StoreId"])
        );
    }
}
