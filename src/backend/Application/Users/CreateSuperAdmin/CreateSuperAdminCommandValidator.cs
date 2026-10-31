using KuyumSmart.Application.Users.Common;

namespace KuyumSmart.Application.Users.CreateSuperAdmin;

public sealed class CreateSuperAdminCommandValidator : AbstractValidator<CreateSuperAdminCommand>
{
    public CreateSuperAdminCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(50).WithName(localizer["PropertyName.Email"]);

        RuleFor(x => x.Password).NewPassword(localizer).WithName(localizer["PropertyName.Password"]);

        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.FirstName"]);

        RuleFor(x => x.LastName).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.LastName"]);
    }
}
