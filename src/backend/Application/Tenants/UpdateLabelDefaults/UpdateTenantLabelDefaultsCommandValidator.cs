namespace KuyumSmart.Application.Tenants.UpdateLabelDefaults;

public sealed class UpdateTenantLabelDefaultsCommandValidator
    : AbstractValidator<UpdateTenantLabelDefaultsCommand>
{
    public UpdateTenantLabelDefaultsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.DefaultLabelType)
            .IsInEnum()
            .When(x => x.DefaultLabelType.HasValue)
            .WithName(localizer["PropertyName.DefaultLabelType"]);

        RuleFor(x => x.DefaultLabelSheetSize)
            .IsInEnum()
            .When(x => x.DefaultLabelSheetSize.HasValue)
            .WithName(localizer["PropertyName.DefaultLabelSheetSize"]);
    }
}
