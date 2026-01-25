using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Current usage information with limits
/// </summary>
public sealed record UsageInfoDto
{
    public required int UserCount { get; init; }
    public required int ProductCount { get; init; }
    public required int StoreCount { get; init; }
    public required SubscriptionPlan Plan { get; init; }
    public required PlanLimitsDto Limits { get; init; }
}

/// <summary>
/// Plan limits DTO
/// </summary>
public sealed record PlanLimitsDto
{
    public required int MaxUsers { get; init; }
    public required int MaxProducts { get; init; }
    public required int MaxStores { get; init; }
    public required string[] Features { get; init; }
}
