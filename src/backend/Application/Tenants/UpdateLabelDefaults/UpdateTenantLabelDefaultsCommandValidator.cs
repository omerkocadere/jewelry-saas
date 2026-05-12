namespace KuyumSmart.Application.Tenants.UpdateLabelDefaults;

public sealed class UpdateTenantLabelDefaultsCommandValidator : AbstractValidator<UpdateTenantLabelDefaultsCommand>
{
    public UpdateTenantLabelDefaultsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.DefaultLabelType)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .When(x => x.DefaultLabelType.HasValue)
            .WithName(localizer["PropertyName.DefaultLabelType"]);

        RuleFor(x => x.DefaultLabelSheetSize)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .When(x => x.DefaultLabelSheetSize.HasValue)
            .WithName(localizer["PropertyName.DefaultLabelSheetSize"]);
    }
}
