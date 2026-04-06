namespace KuyumSmart.Domain.TenantCategorySettings;

public static class TenantCategorySettingErrors
{
    public static readonly Error NoTenantContext = Error.Unauthorized(
        "TenantCategorySetting.Auth.NoTenantContext",
        "Authentication is required to access category settings."
    );

    public static readonly Error CategoryNotFound = Error.NotFound(
        "TenantCategorySetting.Update.CategoryNotFound",
        "The specified category was not found."
    );
}
