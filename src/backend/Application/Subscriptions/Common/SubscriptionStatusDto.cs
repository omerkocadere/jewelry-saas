using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

public sealed record SubscriptionStatusDto
{
    public required SubscriptionStatus Status { get; init; }
    public required AccessLevel AccessLevel { get; init; }
    /// <summary>Active plan info. <c>null</c> when the tenant has no subscription.</summary>
    public PlanInfoDto? Plan { get; init; }
    public int? DaysRemaining { get; init; }
    public bool IsTrial { get; init; }
}
