namespace KuyumSmart.Application.TenantCategorySettings.UpdateTenantCategorySetting;

public sealed class UpdateTenantCategorySettingCommandValidator : AbstractValidator<UpdateTenantCategorySettingCommand>
{
    public UpdateTenantCategorySettingCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.CategoryId.Invalid"])
            .WithName(_ => localizer["PropertyName.CategoryId"]);

        RuleFor(x => x.ProfitMargin)
            .GreaterThanOrEqualTo(0)
            .WithMessage(_ => localizer["Validation.ProfitMargin.Invalid"])
            .WithName(_ => localizer["PropertyName.ProfitMargin"]);
    }
}
