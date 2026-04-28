namespace KuyumSmart.Application.Subscriptions.Common;

public sealed record UsageInfoDto
{
    public required int UserCount { get; init; }
    public required int ProductCount { get; init; }
    public required int StoreCount { get; init; }
    public required PlanInfoDto Plan { get; init; }
    public required SubscriptionLimitsDto Limits { get; init; }
}

public sealed record SubscriptionLimitsDto
{
    public required int SeatCount { get; init; }
    public int? ProductLimit { get; init; }
}
