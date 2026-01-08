using KuyumSmart.Domain.SubscriptionPeriods;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Represents a subscription for a tenant.
/// A subscription tracks the plan, billing cycle, and active status.
/// Status is computed from dates - never stored.
/// </summary>
public sealed class Subscription : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>
    /// Foreign key to the Tenant who owns this subscription.
    /// </summary>
    public int TenantId { get; set; }

    /// <summary>
    /// Current subscription plan (Basic, Pro, Enterprise).
    /// </summary>
    public SubscriptionPlan Plan { get; set; }

    /// <summary>
    /// Billing cycle - Monthly (1) or Yearly (12).
    /// </summary>
    public BillingCycle BillingCycle { get; set; }

    /// <summary>
    /// Date when subscription was first activated.
    /// </summary>
    public DateOnly StartedAt { get; set; }

    /// <summary>
    /// Date when subscription was terminated (null = still active).
    /// Set when subscription is cancelled and inactive period expires.
    /// </summary>
    public DateOnly? EndedAt { get; set; }

    /// <summary>
    /// Scheduled cancellation - subscription will not renew after current period.
    /// Full access remains until grace period expires.
    /// </summary>
    public bool CancelAtPeriodEnd { get; set; }

    /// <summary>
    /// Reason for cancellation (optional).
    /// </summary>
    public string? CancellationReason { get; set; }

    // Navigation properties
    private readonly List<SubscriptionPeriod> _periods = [];

    /// <summary>
    /// All billing periods for this subscription.
    /// </summary>
    public IReadOnlyCollection<SubscriptionPeriod> Periods => _periods.AsReadOnly();

    /// <summary>
    /// Gets the current active period (if any).
    /// </summary>
    /// <param name="referenceDate">The date to check (defaults to today).</param>
    /// <param name="suspensionBufferDays">Number of days after grace period before subscription becomes inactive.</param>
    public SubscriptionPeriod? GetCurrentPeriod(DateOnly? referenceDate = null, int suspensionBufferDays = 30)
    {
        DateOnly date = referenceDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        return _periods
            .Where(p => p.IncludesDate(date, suspensionBufferDays))
            .OrderByDescending(p => p.PeriodStart)
            .FirstOrDefault();
    }

    /// <summary>
    /// Computes the current subscription status from dates.
    /// NEVER store this value - always calculate on demand.
    /// </summary>
    /// <param name="referenceDate">The date to check (defaults to today).</param>
    /// <param name="suspensionBufferDays">Number of days after grace period before subscription becomes inactive.</param>
    public SubscriptionStatus GetCurrentStatus(DateOnly? referenceDate = null, int suspensionBufferDays = 30)
    {
        DateOnly date = referenceDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        // If subscription has been terminated, always inactive
        if (EndedAt is not null && date >= EndedAt)
        {
            return SubscriptionStatus.Inactive;
        }

        var currentPeriod = GetCurrentPeriod(date, suspensionBufferDays);
        if (currentPeriod is null)
        {
            return SubscriptionStatus.Inactive;
        }

        return date switch
        {
            _ when date <= currentPeriod.PeriodEnd => SubscriptionStatus.Active,
            _ when date <= currentPeriod.GracePeriodEnd => SubscriptionStatus.Overdue,
            _ when date <= currentPeriod.GracePeriodEnd.AddDays(suspensionBufferDays) => SubscriptionStatus.Suspended,
            _ => SubscriptionStatus.Inactive,
        };
    }

    /// <summary>
    /// Gets the access level based on current status.
    /// Used for feature gating and UI restrictions.
    /// </summary>
    /// <param name="referenceDate">The date to check (defaults to today).</param>
    /// <param name="suspensionBufferDays">Number of days after grace period before subscription becomes inactive.</param>
    public AccessLevel GetAccessLevel(DateOnly? referenceDate = null, int suspensionBufferDays = 30)
    {
        return GetCurrentStatus(referenceDate, suspensionBufferDays) switch
        {
            SubscriptionStatus.Active or SubscriptionStatus.Overdue => AccessLevel.Full,
            SubscriptionStatus.Suspended => AccessLevel.ReadOnly,
            _ => AccessLevel.PaymentOnly,
        };
    }

    /// <summary>
    /// Adds a new billing period to this subscription.
    /// </summary>
    public void AddPeriod(SubscriptionPeriod period)
    {
        _periods.Add(period);
    }
}
