using KuyumSmart.Application.Users.Common;

namespace KuyumSmart.Application.Tenants.Create;

public sealed class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantName).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.TenantName"]);

        RuleFor(x => x.StoreName).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.StoreName"]);

        RuleFor(x => x.AdminEmail)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(256)
            .WithName(localizer["PropertyName.Email"]);

        RuleFor(x => x.AdminPassword).NewPassword(localizer).WithName(localizer["PropertyName.Password"]);

        RuleFor(x => x.AdminFirstName).MaximumLength(50).WithName(localizer["PropertyName.FirstName"]);

        RuleFor(x => x.AdminLastName).MaximumLength(50).WithName(localizer["PropertyName.LastName"]);

        RuleFor(x => x.PreferredCurrency)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.PreferredCurrency"]);

        RuleFor(x => x.PlanId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(localizer["PropertyName.PlanId"]);

        RuleFor(x => x.BillingCycle)
            .IsInEnum()
            .WithMessage(localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(localizer["PropertyName.BillingCycle"]);

        RuleFor(x => x.SeatCount)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.SeatCount.Invalid"])
            .WithName(localizer["PropertyName.SeatCount"]);
    }
}
