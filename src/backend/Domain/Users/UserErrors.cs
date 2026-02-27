namespace KuyumSmart.Domain.Users;

/// <summary>
/// Domain errors related to user operations.
/// Following the hierarchical naming convention: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class UserErrors
{
    // Registration errors
    public static readonly Error EmailAlreadyExists = Error.Conflict(
        "User.Register.EmailAlreadyExists",
        "Bu e-posta adresiyle zaten bir kullanıcı mevcut."
    );

    public static readonly Error UsernameAlreadyExists = Error.Conflict(
        "User.Register.UsernameAlreadyExists",
        "Bu kullanıcı adı ile zaten bir kullanıcı mevcut."
    );

    public static readonly Error RegistrationFailed = Error.Problem(
        "User.Register.Failed",
        "Kullanıcı kaydı başarısız oldu. Lütfen bilgilerinizi kontrol edin ve tekrar deneyin."
    );

    // Authentication errors
    public static readonly Error InvalidCredentials = Error.Unauthorized(
        "User.Login.InvalidCredentials",
        "Geçersiz e-posta veya şifre."
    );

    public static readonly Error Unauthorized = Error.Unauthorized(
        "User.Auth.Unauthorized",
        "Kullanıcı doğrulanmamış veya oturum geçersiz."
    );

    public static readonly Error Forbidden = Error.Forbidden("User.Auth.Forbidden", "Bu kaynağa erişim izniniz yok.");

    public static readonly Error AccountLocked = Error.Forbidden(
        "User.Login.AccountLocked",
        "Hesap kilitli. Lütfen daha sonra tekrar deneyin veya destek ile iletişime geçin."
    );

    public static readonly Error AccountInactive = Error.Forbidden(
        "User.Login.AccountInactive",
        "Hesap aktif değil. Lütfen destek ile iletişime geçin."
    );

    public static readonly Error EmailNotConfirmed = Error.Forbidden(
        "User.Login.EmailNotConfirmed",
        "E-posta adresi onaylanmamış. Lütfen onay bağlantısı için e-postanızı kontrol edin."
    );

    public static readonly Error TwoFactorRequired = Error.Unauthorized(
        "User.Login.TwoFactorRequired",
        "İki faktörlü kimlik doğrulama kodu gerekli."
    );

    // Token errors
    public static readonly Error InvalidToken = Error.Unauthorized(
        "User.Token.Invalid",
        "Sağlanan token geçersiz veya süresi dolmuş."
    );

    public static readonly Error RefreshTokenExpired = Error.Unauthorized(
        "User.Token.RefreshExpired",
        "Yenileme tokeni süresi dolmuş. Lütfen tekrar giriş yapın."
    );

    public static readonly Error TokenGenerationFailed = Error.Problem(
        "User.Token.GenerationFailed",
        "Kimlik doğrulama tokeni oluşturulamadı."
    );

    // User lookup errors
    public static readonly Error NotFound = Error.NotFound("User.Get.NotFound", "Kullanıcı bulunamadı.");

    public static Error NotFoundWithId(int userId) =>
        Error.NotFound("User.Get.NotFoundById", "User with ID {0} was not found.", userId);

    public static readonly Error NotFoundById = Error.NotFound(
        "User.Get.NotFoundById",
        "Belirtilen ID ile kullanıcı bulunamadı."
    );

    public static readonly Error NotFoundByEmail = Error.NotFound(
        "User.Get.NotFoundByEmail",
        "Belirtilen e-posta ile kullanıcı bulunamadı."
    );

    // Password errors
    public static readonly Error PasswordResetFailed = Error.Problem(
        "User.Password.ResetFailed",
        "Şifre sıfırlama başarısız oldu. Lütfen tekrar deneyin."
    );

    public static readonly Error AdminPasswordResetFailed = Error.Problem(
        "User.AdminPasswordReset.Failed",
        "Yönetici tarafından şifre sıfırlama başarısız oldu."
    );

    public static readonly Error PasswordChangeFailed = Error.Problem(
        "User.Password.ChangeFailed",
        "Şifre değiştirme başarısız oldu. Lütfen mevcut şifrenizin doğru olduğundan emin olun."
    );

    public static readonly Error InvalidCurrentPassword = Error.Validation(
        "User.Password.InvalidCurrent",
        "Mevcut şifre yanlış."
    );

    // Profile update errors
    public static readonly Error UpdateFailed = Error.Problem(
        "User.Update.Failed",
        "Kullanıcı profili güncellenemedi."
    );

    public static readonly Error EmailAlreadyInUse = Error.Conflict(
        "User.Update.EmailAlreadyInUse",
        "Bu e-posta adresi başka bir kullanıcı tarafından kullanılıyor."
    );

    public static readonly Error InvalidUserType = Error.Validation(
        "User.Update.InvalidUserType",
        "Kullanıcı türü uyumsuzluğu."
    );

    // Role errors
    public static readonly Error RoleNotFound = Error.NotFound("User.Role.NotFound", "Belirtilen rol bulunamadı.");

    public static readonly Error RoleAssignmentFailed = Error.Problem(
        "User.Role.AssignmentFailed",
        "Kullanıcıya rol atanamadı."
    );

    public static readonly Error RoleRemovalFailed = Error.Problem(
        "User.Role.RemovalFailed",
        "Kullanıcıdan rol kaldırılamadı."
    );

    public static readonly Error UpdateRoleRemovalFailed = Error.Problem(
        "User.UpdateRole.RemovalFailed",
        "Kullanıcı rolü güncellenirken mevcut roller kaldırılamadı."
    );

    public static readonly Error UpdateRoleAdditionFailed = Error.Problem(
        "User.UpdateRole.AdditionFailed",
        "Kullanıcıya yeni rol atanırken hata oluştu."
    );

    // Email confirmation errors
    public static readonly Error EmailConfirmationFailed = Error.Problem(
        "User.Email.ConfirmationFailed",
        "E-posta onayı başarısız oldu. Bağlantı süresi dolmuş olabilir."
    );

    public static readonly Error EmailAlreadyConfirmed = Error.Conflict(
        "User.Email.AlreadyConfirmed",
        "E-posta adresi zaten onaylanmış."
    );

    // User management errors
    public static readonly Error TenantIdRequired = Error.Validation(
        "User.Create.TenantIdRequired",
        "Kullanıcı oluşturma için TenantId gerekli."
    );

    public static readonly Error InvalidRole = Error.Validation(
        "User.Create.InvalidRole",
        "Rol 'User' veya 'Admin' olmalıdır."
    );

    public static readonly Error CannotDeleteLastAdmin = Error.Conflict(
        "User.Delete.LastAdmin",
        "Kiracının son yönetici kullanıcısı silinemez."
    );
}
