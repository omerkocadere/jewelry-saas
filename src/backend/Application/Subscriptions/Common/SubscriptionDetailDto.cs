using System.Text.Json.Serialization;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Detailed subscription information including periods and payments.
/// </summary>
public sealed record SubscriptionDetailDto
{
    // Subscription-level fields (formerly SubscriptionDto)
    public required int Id { get; init; }
    public required PlanInfoDto Plan { get; init; }
    public required BillingCycle BillingCycle { get; init; }
    public required int SeatCount { get; init; }
    public required decimal EffectivePricePerSeat { get; init; }
    public int? EffectiveProductLimit { get; init; }
    public decimal? PricePerSeatOverride { get; init; }
    public int? ProductLimitOverride { get; init; }

    public required List<SubscriptionPeriodDto> Periods { get; init; }
    public required List<PaymentDto> Payments { get; init; }

    public required SubscriptionStatus CurrentStatus { get; init; }
    public required AccessLevel AccessLevel { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DaysUntilExpiry { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? PaidUntilDate { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SubscriptionPeriodDto? CurrentPeriod { get; init; }

    public required UsageInfoDto Usage { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? StandardPrice { get; init; }

    public bool CancelAtPeriodEnd { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CancellationReason { get; init; }
}
