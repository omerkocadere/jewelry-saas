namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Domain errors for subscription operations.
/// Following the pattern: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class SubscriptionErrors
{
    public static readonly Error NotFound = Error.NotFound("Subscription.NotFound", "Abonelik bulunamadı.");

    public static readonly Error TenantAlreadyHasActiveSubscription = Error.Conflict(
        "Subscription.Create.AlreadyActive",
        "Kiracının zaten aktif bir aboneliği var."
    );

    public static readonly Error AlreadyCancelled = Error.Conflict(
        "Subscription.Cancel.AlreadyCancelled",
        "Abonelik zaten iptal edilmiş. Tekrar iptal edilemez."
    );

    public static readonly Error UpdateNoChange = Error.Validation(
        "Subscription.Update.NoChange",
        "En az bir değişiklik yapılmalıdır (Plan veya Faturalama Döngüsü)."
    );

    public static readonly Error DuplicateTransactionReference = Error.Conflict(
        "Subscription.Payment.DuplicateReference",
        "Bu işlem referansıyla zaten bir ödeme kaydedilmiş. Aynı dekont numarası tekrar kullanılamaz."
    );

    public static readonly Error GetByTenantUnauthorized = Error.Unauthorized(
        "Subscription.GetByTenant.Unauthorized",
        "Abonelik detaylarını görüntüleme yetkiniz yok."
    );

    public static Error UserLimitReached(int current, int max) =>
        Error.Forbidden(
            "Subscription.Limit.UsersReached",
            "User limit reached ({0}/{1}). Upgrade your plan to add more users.",
            current,
            max
        );

    public static Error StoreLimitReached(int current, int max) =>
        Error.Forbidden(
            "Subscription.Limit.StoresReached",
            "Store limit reached ({0}/{1}). Upgrade your plan to add more stores.",
            current,
            max
        );

    public static Error ProductLimitReached(int current, int max) =>
        Error.Forbidden(
            "Subscription.Limit.ProductsReached",
            "Product limit reached ({0}/{1}). Upgrade your plan to add more products.",
            current,
            max
        );
}
