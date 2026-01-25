using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Domain.SubscriptionPeriods;

/// <summary>
/// Represents a single billing period within a subscription.
/// Each period has a start date, end date, grace period, and optional payment.
/// </summary>
public sealed class SubscriptionPeriod : BaseAuditableEntity<int>
{
    /// <summary>
    /// Foreign key to the parent Subscription.
    /// </summary>
    public int SubscriptionId { get; set; }

    /// <summary>
    /// Start date of this billing period (inclusive).
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// End date of this billing period (inclusive).
    /// </summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Grace period end date (usually PeriodEnd + 7 days).
    /// After this date, subscription enters Suspended status.
    /// </summary>
    public DateOnly GracePeriodEnd { get; set; }

    /// <summary>
    /// Amount charged for this period.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Snapshot of subscription plan at period creation.
    /// Preserved even if plan changes mid-period.
    /// </summary>
    public SubscriptionPlan PlanSnapshot { get; set; }

    /// <summary>
    /// Indicates if this period is a free trial (Amount = 0).
    /// </summary>
    public bool IsTrial { get; set; }

    /// <summary>
    /// Foreign key to Payment that covers this period (null = unpaid).
    /// </summary>
    public int? PaymentId { get; set; }

    // Navigation properties

    /// <summary>
    /// Parent subscription.
    /// </summary>
    public Subscription Subscription { get; set; } = null!;

    /// <summary>
    /// Payment that covers this period (null if unpaid).
    /// </summary>
    public Payment? Payment { get; set; }

    /// <summary>
    /// Calculates the number of days until the period expires (based on PeriodEnd, not GracePeriodEnd).
    /// Returns positive number if period is active, negative if already expired.
    /// </summary>
    /// <param name="referenceDate">The date to calculate from (usually today).</param>
    /// <returns>
    /// Days until <see cref="PeriodEnd"/> (positive = future, negative = past).
    /// </returns>
    public int GetDaysUntilExpiry(DateOnly referenceDate)
    {
        return PeriodEnd.DayNumber - referenceDate.DayNumber;
    }
}
