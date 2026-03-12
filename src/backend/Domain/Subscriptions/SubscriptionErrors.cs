namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Domain errors for subscription operations.
/// Following the pattern: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class SubscriptionErrors
{
    public static readonly Error NotFound = Error.NotFound("Subscription.NotFound", "Subscription not found.");

    public static readonly Error TenantAlreadyHasActiveSubscription = Error.Conflict(
        "Subscription.Create.AlreadyActive",
        "Tenant already has an active subscription."
    );

    public static readonly Error AlreadyCancelled = Error.Conflict(
        "Subscription.Cancel.AlreadyCancelled",
        "Subscription is already cancelled."
    );

    public static readonly Error UpdateNoChange = Error.Validation(
        "Subscription.Update.NoChange",
        "At least one change is required (Plan or Billing Cycle)."
    );

    public static readonly Error DuplicateTransactionReference = Error.Conflict(
        "Subscription.Payment.DuplicateReference",
        "A payment with this transaction reference already exists."
    );

    public static readonly Error NoPeriodToSupplement = Error.Validation(
        "Subscription.Payment.NoPeriodToSupplement",
        "No existing billing period found to attach a supplementary payment to."
    );

    public static readonly Error CancelledAtPeriodEnd = Error.Conflict(
        "Subscription.Payment.CancelledAtPeriodEnd",
        "Subscription is scheduled for cancellation and cannot start a new billing period."
    );

    public static readonly Error NotCancelled = Error.Conflict(
        "Subscription.Reactivate.NotCancelled",
        "Subscription is not scheduled for cancellation. Only subscriptions marked for cancellation at period end can be reactivated."
    );

    public static readonly Error GetByTenantUnauthorized = Error.Forbidden(
        "Subscription.GetByTenant.Unauthorized",
        "You are not authorized to view this subscription's details."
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
