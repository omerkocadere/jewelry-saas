namespace KuyumSmart.Application.TenantCategorySettings.UpdateTenantCategorySetting;

public sealed class UpdateTenantCategorySettingCommandValidator : AbstractValidator<UpdateTenantCategorySettingCommand>
{
    public UpdateTenantCategorySettingCommandValidator()
    {
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Kategori Id 0'dan büyük olmalıdır.");

        RuleFor(x => x.ProfitMargin).GreaterThanOrEqualTo(0).WithMessage("Kar marjı 0'dan büyük olmalıdır.");
    }
}
