using System.Text.Json.Serialization;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

public sealed record SubscriptionPeriodDto
{
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public required decimal Amount { get; init; }
    public required SubscriptionPlan PlanSnapshot { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public required bool IsTrial { get; init; }
}
