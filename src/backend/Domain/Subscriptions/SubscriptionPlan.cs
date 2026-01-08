namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Subscription plan tiers for tenants.
/// </summary>
public enum SubscriptionPlan
{
    /// <summary>
    /// Basic plan with limited features.
    /// </summary>
    Basic = 1,

    /// <summary>
    /// Professional plan with advanced features.
    /// </summary>
    Pro = 2,

    /// <summary>
    /// Enterprise plan with all features unlocked.
    /// </summary>
    Enterprise = 3,
}
