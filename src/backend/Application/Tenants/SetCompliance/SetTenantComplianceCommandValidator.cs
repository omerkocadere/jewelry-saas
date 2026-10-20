namespace KuyumSmart.Application.Tenants.SetCompliance;

public class SetTenantComplianceCommandValidator : AbstractValidator<SetTenantComplianceCommand>
{
    public SetTenantComplianceCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Tenant.Id.Invalid"])
            .WithName(localizer["PropertyName.Id"]);
    }
}
