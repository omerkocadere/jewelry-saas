using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Subscription status information DTO
/// CLEAN: No redundant computed fields - frontend computes IsActive, CanAdd/Edit from Status/AccessLevel
/// </summary>
public sealed record SubscriptionStatusDto
{
    /// <summary>
    /// Computed subscription status (Active, Overdue, Suspended, Inactive)
    /// </summary>
    public required SubscriptionStatus Status { get; init; }

    /// <summary>
    /// Access level determines what user can do (Full, ReadOnly, PaymentOnly)
    /// </summary>
    public required AccessLevel AccessLevel { get; init; }

    /// <summary>
    /// Current subscription plan
    /// </summary>
    public required SubscriptionPlan Plan { get; init; }

    /// <summary>
    /// Days until grace period ends (null if inactive or no active period)
    /// Negative = expired, 0 = expires today, Positive = days remaining
    /// </summary>
    public int? DaysUntilExpiry { get; init; }

    /// <summary>
    /// Standard price for current plan (monthly rate)
    /// </summary>
    public decimal? StandardPrice { get; init; }
}
