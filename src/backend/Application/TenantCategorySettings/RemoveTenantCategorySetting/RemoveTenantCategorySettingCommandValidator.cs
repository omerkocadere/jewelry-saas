namespace KuyumSmart.Application.TenantCategorySettings.RemoveTenantCategorySetting;

public sealed class RemoveTenantCategorySettingCommandValidator : AbstractValidator<RemoveTenantCategorySettingCommand>
{
    public RemoveTenantCategorySettingCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.CategoryId.Invalid"])
            .WithName(localizer["PropertyName.CategoryId"]);
    }
}
