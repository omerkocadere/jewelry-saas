using KuyumSmart.Domain.SubscriptionPeriods;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Immutable snapshot of subscription status computed at a point in time.
/// Contains all status-related information in a single object.
/// </summary>
/// <param name="Status">Current subscription status (Active, Overdue, Suspended, Inactive)</param>
/// <param name="AccessLevel">Derived access level (Full, ReadOnly, PaymentOnly)</param>
/// <param name="DaysRemaining">Days until status changes, null if Inactive</param>
/// <param name="IsTrial">Whether current period is a trial period</param>
/// <param name="CurrentPeriod">The period used for status calculation. Non-null when a period was found during lookup (e.g. unpaid period, expired trial, or post-period-end cancellation). Null only when no covering period exists at all.</param>
public sealed record SubscriptionStatusSnapshot(
    SubscriptionStatus Status,
    AccessLevel AccessLevel,
    int? DaysRemaining,
    bool IsTrial,
    SubscriptionPeriod? CurrentPeriod
);
