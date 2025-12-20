namespace KuyumSmart.Domain.Products;

public static class TenantCategorySettingsErrors
{
    public static readonly Error NoTenantContext = Error.Unauthorized(
        "TenantCategorySettings.Get.NoTenantContext",
        "Tenant context is required to retrieve category settings"
    );
}
