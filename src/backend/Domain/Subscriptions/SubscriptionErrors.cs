namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Domain errors for subscription operations.
/// Following the pattern: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class SubscriptionErrors
{
    public static readonly Error CurrentPeriodNotFound = Error.Problem(
        "Subscription.CurrentPeriod.NotFound",
        "Aboneliğin bugünkü tarihi kapsayan aktif bir dönemi bulunamadı. Veri bütünlüğü hatası."
    );

    // Creation errors
    public static readonly Error InvalidStartDate = Error.Validation(
        "Subscription.Create.InvalidStartDate",
        "Abonelik başlangıç tarihi gelecekte olamaz."
    );

    public static readonly Error InvalidBillingCycle = Error.Validation(
        "Subscription.Create.InvalidBillingCycle",
        "Geçersiz fatura döngüsü belirtildi."
    );

    public static readonly Error TenantAlreadyHasActiveSubscription = Error.Conflict(
        "Subscription.Create.AlreadyActive",
        "Kiracının zaten aktif bir aboneliği var."
    );

    // Period creation errors
    public static readonly Error InvalidPeriodDates = Error.Validation(
        "Subscription.CreatePeriod.InvalidDates",
        "Dönem bitiş tarihi, başlangıç tarihinden sonra olmalıdır."
    );

    public static readonly Error InvalidGracePeriod = Error.Validation(
        "Subscription.CreatePeriod.InvalidGrace",
        "Ek süre (grace) bitiş tarihi, dönem bitiş tarihinden sonra olmalıdır."
    );

    public static readonly Error NegativeAmount = Error.Validation(
        "Subscription.CreatePeriod.NegativeAmount",
        "Dönem tutarı negatif olamaz."
    );

    public static readonly Error TrialWithNonZeroAmount = Error.Validation(
        "Subscription.CreatePeriod.TrialAmountMismatch",
        "Deneme dönemi tutarı sıfır olmalıdır."
    );

    // Renewal errors
    public static readonly Error CannotRenewCancelledSubscription = Error.Validation(
        "Subscription.Renew.Cancelled",
        "İptal edilmiş bir abonelik yenilenemez. Yeni bir abonelik oluşturun."
    );

    public static readonly Error CannotRenewWithUnpaidPeriods = Error.Validation(
        "Subscription.Renew.UnpaidPeriods",
        "Ödenmemiş dönemler varken abonelik yenilenemez. Önce ödeme kaydedin."
    );

    public static readonly Error PeriodAlreadyExists = Error.Conflict(
        "Subscription.Renew.PeriodExists",
        "Bu tarih aralığı için zaten bir fatura dönemi mevcut."
    );

    public static Error BillingCycleAlreadySet(BillingCycle billingCycle) =>
        Error.Validation(
            "Subscription.BillingCycle.AlreadySet",
            $"Subscription zaten {billingCycle} faturalama döngüsünde."
        );

    // Cancellation errors
    public static readonly Error AlreadyCancelled = Error.Conflict(
        "Subscription.Cancel.AlreadyCancelled",
        "Abonelik zaten iptal edilmiş. Tekrar iptal edilemez."
    );

    public static readonly Error SubscriptionAlreadyCancelled = Error.Conflict(
        "Subscription.Cancel.AlreadyCancelled",
        "Abonelik zaten iptal edilmiş."
    );

    public static readonly Error CannotCancelInactiveSubscription = Error.Validation(
        "Subscription.Cancel.Inactive",
        "Pasif bir abonelik iptal edilemez."
    );

    // Upgrade/Downgrade errors
    public static readonly Error SamePlanUpgrade = Error.Validation(
        "Subscription.Upgrade.SamePlan",
        "Aynı pakete yükseltme yapılamaz."
    );

    public static readonly Error InvalidPlanTransition = Error.Validation(
        "Subscription.Upgrade.InvalidTransition",
        "Geçersiz paket geçişi belirtildi."
    );

    // Grace extension errors
    public static readonly Error CannotExtendGraceForActivePeriod = Error.Validation(
        "Subscription.ExtendGrace.PeriodActive",
        "Abonelik hala aktifken ek süre (grace) uzatılamaz."
    );

    public static readonly Error CannotExtendGraceForInactive = Error.Validation(
        "Subscription.ExtendGrace.Inactive",
        "Pasif abonelik için ek süre (grace) uzatılamaz."
    );

    public static readonly Error InvalidGraceExtensionDays = Error.Validation(
        "Subscription.ExtendGrace.InvalidDays",
        "Ek süre (grace) uzatımı 1 ile 30 gün arasında olmalıdır."
    );

    // Reactivation errors
    public static readonly Error CannotReactivateActiveSubscription = Error.Validation(
        "Subscription.Reactivate.AlreadyActive",
        "Abonelik zaten aktif."
    );

    public static readonly Error SubscriptionNotFound = Error.NotFound("Subscription.NotFound", "Abonelik bulunamadı.");

    public static readonly Error SubscriptionPeriodNotFound = Error.NotFound(
        "Subscription.Period.NotFound",
        "Abonelik dönemi bulunamadı."
    );

    // Additional quick access errors for command handlers
    public static readonly Error NotFound = Error.NotFound("Subscription.NotFound", "Abonelik bulunamadı.");

    public static readonly Error AlreadyHasActiveSubscription = Error.Conflict(
        "Subscription.AlreadyHasActiveSubscription",
        "Bu kiracının zaten aktif bir aboneliği var."
    );

    public static readonly Error NoPeriod = Error.Problem("Subscription.NoPeriod", "Aboneliğin aktif bir dönemi yok.");

    public static readonly Error InvalidPlanChange = Error.Validation(
        "Subscription.InvalidPlanChange",
        "Geçersiz paket değişikliği. Yükseltme için üst paketi, düşürme için alt paketi seçin."
    );

    // Update errors
    public static readonly Error UpdateNoChange = Error.Validation(
        "Subscription.Update.NoChange",
        "En az bir değişiklik yapılmalıdır (Plan veya Faturalama Döngüsü)."
    );

    // Authorization errors
    public static readonly Error GetByTenantUnauthorized = Error.Unauthorized(
        "Subscription.GetByTenant.Unauthorized",
        "You are not authorized to view subscription details."
    );

    // Feature gating errors
    public static Error UserLimitReached(int current, int max) =>
        Error.Forbidden(
            "Subscription.Limit.UsersReached",
            $"Kullanıcı limiti aşıldı ({current}/{max}). Daha fazla kullanıcı eklemek için paketinizi yükseltin."
        );

    public static Error StoreLimitReached(int current, int max) =>
        Error.Forbidden(
            "Subscription.Limit.StoresReached",
            $"Mağaza limiti aşıldı ({current}/{max}). Daha fazla mağaza eklemek için paketinizi yükseltin."
        );

    public static Error ProductLimitReached(int current, int max) =>
        Error.Forbidden(
            "Subscription.Limit.ProductsReached",
            $"Ürün limiti aşıldı ({current}/{max}). Daha fazla ürün eklemek için paketinizi yükseltin."
        );

    public static Error FeatureNotAvailable(string featureName, SubscriptionPlan requiredPlan) =>
        Error.Forbidden(
            "Subscription.Limit.FeatureNotAvailable",
            $"'{featureName}' özelliği mevcut pakette kullanılamaz. {requiredPlan} veya üzeri bir pakete geçin."
        );
}
