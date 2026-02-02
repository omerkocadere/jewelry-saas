namespace KuyumSmart.Domain.Tenants;

/// <summary>
/// Domain errors related to Tenant operations.
/// Error codes follow hierarchical naming: Tenant.{Feature}.{ErrorType}
/// </summary>
public static class TenantErrors
{
    // ============================================================
    // Query/Read Errors
    // ============================================================

    public static readonly Error NotFound = Error.NotFound("Tenant.Query.NotFound", "Belirtilen kiracı bulunamadı.");

    public static readonly Error Inactive = Error.Problem(
        "Tenant.Query.Inactive",
        "Kiracı şu anda pasif ve erişilemez."
    );

    // ============================================================
    // Create Errors
    // ============================================================

    public static readonly Error NameRequired = Error.Validation(
        "Tenant.Create.NameRequired",
        "Kiracı adı zorunludur."
    );

    public static readonly Error NameAlreadyExists = Error.Conflict(
        "Tenant.Create.NameAlreadyExists",
        "Bu isme sahip bir kiracı zaten mevcut."
    );

    // ============================================================
    // Update Errors
    // ============================================================

    public static readonly Error CannotDeactivateWithActiveUsers = Error.Problem(
        "Tenant.Update.CannotDeactivateWithActiveUsers",
        "Aktif kullanıcıları olan bir kiracı pasif hale getirilemez. Lütfen önce tüm kullanıcıları pasifleştirin veya kaldırın."
    );

    // ============================================================
    // Delete Errors
    // ============================================================

    public static readonly Error CannotDeleteWithActiveStores = Error.Problem(
        "Tenant.Delete.CannotDeleteWithActiveStores",
        "Aktif mağazaları olan bir kiracı silinemez. Lütfen önce tüm mağazaları silin."
    );

    // ============================================================
    // Authorization Errors
    // ============================================================

    public static readonly Error AccessDenied = Error.Forbidden(
        "Tenant.Auth.AccessDenied",
        "Bu kiracının kaynaklarına erişim izniniz yok."
    );

    public static readonly Error TenantContextRequired = Error.Unauthorized(
        "Tenant.Auth.ContextRequired",
        "Bu işlem için kiracı bağlamı gereklidir."
    );
}
