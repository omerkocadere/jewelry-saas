using System.Text.Json.Serialization;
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
    /// Days remaining until status changes (meaning depends on Status: Active=period end, Overdue=grace end, Suspended=suspension end, Inactive=null). Always >= 0 when present.
    /// </summary>
    public int? DaysRemaining { get; init; }

    /// <summary>
    /// Indicates if current period is a trial (for trial-specific messages)
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsTrial { get; init; }

    /// <summary>
    /// Standard price for current plan (monthly rate)
    /// </summary>
    public decimal? StandardPrice { get; init; }
}
