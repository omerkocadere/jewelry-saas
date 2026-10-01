using System.Text.Json.Serialization;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

public sealed record SubscriptionPeriodDto
{
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public required decimal Amount { get; init; }
    public required int PlanIdSnapshot { get; init; }

    /// <summary>The product areas the plan opened when the period was billed, by name.</summary>
    public required IReadOnlyList<TenantModules> EnabledModulesSnapshot { get; init; }

    public required int SeatCountSnapshot { get; init; }
    public required decimal EffectivePricePerSeatSnapshot { get; init; }
    public required decimal MonthlyDiscountSnapshot { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public required bool IsTrial { get; init; }
}
