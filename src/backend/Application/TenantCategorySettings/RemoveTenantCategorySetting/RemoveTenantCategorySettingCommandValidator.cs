namespace KuyumSmart.Application.TenantCategorySettings.RemoveTenantCategorySetting;

public sealed class RemoveTenantCategorySettingCommandValidator : AbstractValidator<RemoveTenantCategorySettingCommand>
{
    public RemoveTenantCategorySettingCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.CategoryId.Invalid"])
            .WithName(_ => localizer["PropertyName.CategoryId"]);
    }
}
