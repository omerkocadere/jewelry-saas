namespace KuyumSmart.Domain.Users;

/// <summary>
/// Domain errors related to user impersonation operations.
/// Following the hierarchical naming convention: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class ImpersonationErrors
{
    public static readonly Error NotSuperAdmin = Error.Forbidden(
        "Impersonation.Auth.NotSuperAdmin",
        "Sadece SuperAdmin kullanıcıları başka kullanıcılar olarak giriş yapabilir."
    );

    public static readonly Error CannotImpersonateSuperAdmin = Error.Forbidden(
        "Impersonation.Target.IsSuperAdmin",
        "SuperAdmin kullanıcıları başka bir kullanıcı olarak taklit edilemez."
    );

    public static readonly Error UserNotFound = Error.NotFound(
        "Impersonation.Target.NotFound",
        "Taklit edilecek kullanıcı bulunamadı."
    );

    public static readonly Error UserDeleted = Error.Forbidden(
        "Impersonation.Target.Deleted",
        "Silinmiş kullanıcılar olarak giriş yapılamaz."
    );

    public static readonly Error UserHasNoTenant = Error.Validation(
        "Impersonation.Target.NoTenant",
        "Kullanıcı bir kiracıya ait değil."
    );

    public static readonly Error TenantNotFound = Error.NotFound(
        "Impersonation.Tenant.NotFound",
        "Kullanıcının kiracısı bulunamadı."
    );

    public static readonly Error TokenGenerationFailed = Error.Problem(
        "Impersonation.Token.GenerationFailed",
        "Kimlik doğrulama tokeni oluşturulamadı."
    );

    public static readonly Error PrincipalCreationFailed = Error.Problem(
        "Impersonation.Principal.CreationFailed",
        "Kullanıcı kimlik principal'ı oluşturulamadı."
    );

    public static readonly Error NotImpersonating = Error.Validation(
        "Impersonation.Exit.NotImpersonating",
        "Bu oturum bir impersonation oturumu değil."
    );
}
