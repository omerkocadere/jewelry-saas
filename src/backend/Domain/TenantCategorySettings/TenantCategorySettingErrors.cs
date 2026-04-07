namespace KuyumSmart.Domain.TenantCategorySettings;

public static class TenantCategorySettingErrors
{
    public static readonly Error CategoryNotFound = Error.NotFound(
        "TenantCategorySetting.Update.CategoryNotFound",
        "The specified category was not found."
    );
}
