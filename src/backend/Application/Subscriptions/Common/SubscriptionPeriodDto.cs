using System.Text.Json.Serialization;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

public sealed record SubscriptionPeriodDto
{
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }

    /// <summary>What the period cost the tenant — the amount said as it was opened; 0 for a trial or a period given free.</summary>
    public required decimal Amount { get; init; }
    public required int PlanIdSnapshot { get; init; }

    /// <summary>The product areas the plan opened when the period was billed, by name.</summary>
    public required IReadOnlyList<TenantModules> EnabledModulesSnapshot { get; init; }

    public required int SeatCountSnapshot { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public required bool IsTrial { get; init; }
}
