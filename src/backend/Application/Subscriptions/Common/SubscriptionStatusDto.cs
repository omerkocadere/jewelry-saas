using System.ComponentModel;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <remarks>
/// Immutable, so the cache hands the subscription gate — every request — and every open price board — every
/// tick — the one copy instead of deserializing one per read.
/// </remarks>
[ImmutableObject(true)]
public sealed record SubscriptionStatusDto
{
    public required SubscriptionStatus Status { get; init; }
    public required AccessLevel AccessLevel { get; init; }

    /// <summary>Active plan info. <c>null</c> when the tenant has no subscription.</summary>
    public PlanInfoDto? Plan { get; init; }
    public int? DaysRemaining { get; init; }
    public bool IsTrial { get; init; }

    /// <summary>True when the tenant has been granted VIP status, bypassing all subscription enforcement.</summary>
    public bool IsVip { get; init; }
}
