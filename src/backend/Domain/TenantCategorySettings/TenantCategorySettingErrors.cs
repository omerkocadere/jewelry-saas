namespace KuyumSmart.Domain.TenantCategorySettings;

public static class TenantCategorySettingErrors
{
    public static readonly Error NoTenantContext = Error.Unauthorized(
        "TenantCategorySetting.NoTenantContext",
        "Kategori ayarlarına erişmek için oturum bilgisi gereklidir."
    );

    public static readonly Error CategoryNotFound = Error.NotFound(
        "TenantCategorySetting.Update.CategoryNotFound",
        "Belirtilen kategori bulunamadı."
    );
}
