namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Access level for feature gating based on subscription status.
/// </summary>
public enum AccessLevel
{
    /// <summary>
    /// Full access - Active subscription, all features available.
    /// </summary>
    Full,

    /// <summary>
    /// Read-only access - Suspended subscription, can view data but cannot modify.
    /// </summary>
    ReadOnly,

    /// <summary>
    /// Payment-only access - Inactive subscription, can only access payment page.
    /// </summary>
    PaymentOnly,
}
