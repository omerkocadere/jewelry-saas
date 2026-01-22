using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Subscription DTO with basic information
/// </summary>
public sealed record SubscriptionDto
{
    public required int Id { get; init; }
    public required SubscriptionPlan Plan { get; init; }
    public required BillingCycle BillingCycle { get; init; }
}
