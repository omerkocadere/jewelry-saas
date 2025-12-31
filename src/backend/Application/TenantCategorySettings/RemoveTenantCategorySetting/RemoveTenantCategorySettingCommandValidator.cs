namespace KuyumSmart.Application.TenantCategorySettings.RemoveTenantCategorySetting;

public sealed class RemoveTenantCategorySettingCommandValidator : AbstractValidator<RemoveTenantCategorySettingCommand>
{
    public RemoveTenantCategorySettingCommandValidator()
    {
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Kategori ID 0'dan büyük olmalıdır.");
    }
}
