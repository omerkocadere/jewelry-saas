namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Defines billing cycle duration for subscriptions.
/// </summary>
public enum BillingCycle
{
    /// <summary>
    /// Monthly billing - renews every 1 month.
    /// </summary>
    Monthly = 1,

    /// <summary>
    /// Yearly billing - renews every 12 months.
    /// </summary>
    Yearly = 12,
}
