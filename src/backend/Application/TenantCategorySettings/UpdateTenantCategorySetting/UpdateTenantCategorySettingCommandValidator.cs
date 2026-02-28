namespace KuyumSmart.Application.TenantCategorySettings.UpdateTenantCategorySetting;

public sealed class UpdateTenantCategorySettingCommandValidator : AbstractValidator<UpdateTenantCategorySettingCommand>
{
    public UpdateTenantCategorySettingCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.CategoryId.Invalid"])
            .WithName(localizer["PropertyName.CategoryId"]);

        RuleFor(x => x.ProfitMargin)
            .GreaterThanOrEqualTo(0)
            .WithMessage(localizer["Validation.ProfitMargin.Invalid"])
            .WithName(localizer["PropertyName.ProfitMargin"]);
    }
}
