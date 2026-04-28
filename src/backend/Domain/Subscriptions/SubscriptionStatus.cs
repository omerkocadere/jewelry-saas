namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Computed subscription status - NEVER stored in database.
/// Status is calculated from dates and payment state.
/// </summary>
public enum SubscriptionStatus
{
    /// <summary>
    /// Current date is within PeriodEnd - full access to all features.
    /// </summary>
    Active,

    /// <summary>
    /// Current date is between PeriodEnd and GracePeriodEnd - full access with payment reminder banner.
    /// </summary>
    Overdue,

    /// <summary>
    /// Current date is between GracePeriodEnd and GracePeriodEnd + <c>SuspensionPeriodDays</c> (config) - read-only access.
    /// </summary>
    Suspended,

    /// <summary>
    /// Current date is beyond GracePeriodEnd + <c>SuspensionPeriodDays</c> (config) - payment-only access.
    /// </summary>
    Inactive,
}
