using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Domain.SubscriptionPeriods;

/// <summary>
/// Represents a single billing period within a subscription.
/// Each period has a start date, end date, grace period, and optional payment.
/// </summary>
public sealed class SubscriptionPeriod : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>The tenant of the subscription it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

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
    /// What this period cost the tenant: the amount agreed with it and said by the platform as the period was
    /// opened. 0 for a trial, and for a tenant that pays nothing.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Snapshot of the plan's ID at the moment this period was created.
    /// Preserved even if the subscription's plan or overrides change mid-period.
    /// </summary>
    public int PlanIdSnapshot { get; set; }

    /// <summary>Snapshot of the modules enabled when this period was created.</summary>
    public TenantModules EnabledModulesSnapshot { get; set; }

    /// <summary>Snapshot of seat count when this period was created.</summary>
    public int SeatCountSnapshot { get; set; }

    /// <summary>
    /// Indicates if this period is a free trial (Amount = 0).
    /// </summary>
    public bool IsTrial { get; set; }

    // Navigation properties

    /// <summary>
    /// Parent subscription.
    /// </summary>
    public Subscription? Subscription { get; set; }

    /// <summary>
    /// All payments linked to this period (1-to-many).
    /// Includes the primary payment that created this period and any supplementary payments (e.g., upgrade price difference).
    /// </summary>
    public List<Payment> Payments { get; set; } = [];
}
