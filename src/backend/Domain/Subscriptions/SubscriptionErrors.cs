namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Domain errors for subscription operations.
/// Following the pattern: {Entity}.{Feature}.{ErrorType}
/// </summary>
public static class SubscriptionErrors
{
    public static readonly Error NotFound = Error.NotFound("Subscription.Get.NotFound", "Subscription not found.");

    /// <summary>
    /// The counter's screens (products, POS, sales, …) on a plan without Core — an online-orders-only plan.
    /// </summary>
    public static readonly Error CoreModuleNotEnabled = Error.Forbidden(
        "Subscription.Module.CoreNotEnabled",
        "This screen is not part of this tenant's subscription plan."
    );

    public static readonly Error TenantAlreadyHasSubscription = Error.Conflict(
        "Subscription.Create.AlreadyExists",
        "Tenant already has a subscription."
    );

    public static readonly Error AlreadyCancelled = Error.Conflict(
        "Subscription.Cancel.AlreadyCancelled",
        "Subscription is already cancelled."
    );

    public static readonly Error UpdateNoChange = Error.Validation(
        "Subscription.Update.NoChange",
        "At least one change is required (plan, billing cycle, seat count, or product limit)."
    );

    public static readonly Error DuplicateTransactionReference = Error.Conflict(
        "Subscription.Payment.DuplicateReference",
        "A payment with this transaction reference already exists."
    );

    public static readonly Error DuplicatePayment = Error.Conflict(
        "Subscription.Payment.Duplicate",
        "An identical payment was just recorded. If this is a separate payment, add a transaction reference to distinguish it."
    );

    public static readonly Error NoPeriodToSupplement = Error.Validation(
        "Subscription.Payment.NoPeriodToSupplement",
        "No existing billing period found to attach a supplementary payment to."
    );

    public static readonly Error SupplementaryAmountRequired = Error.Validation(
        "Subscription.Payment.SupplementaryAmountRequired",
        "Supplementary payments must specify an explicit amount."
    );

    /// <summary>A period opened with no amount said. An amount left out is not a period given free: that is a 0, said.</summary>
    public static readonly Error AmountRequired = Error.Validation(
        "Subscription.Payment.AmountRequired",
        "State the amount collected for the period — 0 for a period given at no charge."
    );

    /// <summary>
    /// More periods than three years' worth on the subscription's cycle. The validator caps every payment
    /// at 36, but does not know the cycle: 36 yearly periods would open 36 years of service.
    /// </summary>
    public static Error PeriodCountTooLarge(int maxPeriods) =>
        Error.Validation(
            "Subscription.Payment.PeriodCountTooLarge",
            "One payment can open at most {0} periods on this billing cycle — three years.",
            maxPeriods
        );

    public static readonly Error NotScheduledForCancellation = Error.Conflict(
        "Subscription.UndoCancellation.NotScheduledForCancellation",
        "Subscription is not scheduled for cancellation. Only subscriptions marked for cancellation at period end can have the cancellation undone."
    );

    public static readonly Error AccessDenied = Error.Forbidden(
        "Subscription.Auth.AccessDenied",
        "You are not authorized to view this subscription's details."
    );

    public static Error SeatLimitReached(int current, int seatCount) =>
        Error.Forbidden(
            "Subscription.Limit.SeatsReached",
            "Seat limit reached ({0}/{1}). Increase your seat count to add more users.",
            current,
            seatCount
        );

    public static Error SeatCountBelowActiveUsers(int activeUsers, int requestedSeats) =>
        Error.Validation(
            "Subscription.Seats.BelowActiveUsers",
            "Cannot reduce seats to {1}: {0} users are currently active. Deactivate users first.",
            activeUsers,
            requestedSeats
        );

    public static Error ProductLimitReached(int current, int max) =>
        Error.Forbidden(
            "Subscription.Limit.ProductsReached",
            "Product limit reached ({0}/{1}). Contact support to increase your product cap.",
            current,
            max
        );
}
