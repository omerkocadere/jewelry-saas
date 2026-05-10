namespace KuyumSmart.Application.Tenants.SetVip;

/// <summary>
/// Validator for SetTenantVipCommand.
/// </summary>
public class SetTenantVipCommandValidator : AbstractValidator<SetTenantVipCommand>
{
    public SetTenantVipCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Tenant.Id.Invalid"])
            .WithName(localizer["PropertyName.Id"]);
    }
}
