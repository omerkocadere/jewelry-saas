using System.Text.Json.Serialization;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Common;

/// <summary>
/// Detailed subscription information including periods and payments
/// </summary>
public sealed record SubscriptionDetailDto
{
    public required SubscriptionDto Subscription { get; init; }
    public required List<SubscriptionPeriodDto> Periods { get; init; }
    public required List<PaymentDto> Payments { get; init; }

    // Computed fields
    public required SubscriptionStatus CurrentStatus { get; init; }
    public required AccessLevel AccessLevel { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DaysUntilExpiry { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? PaidUntilDate { get; init; } // Latest paid period's end date

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SubscriptionPeriodDto? CurrentPeriod { get; init; } // Period containing TODAY (billing period user is in)

    public required UsageInfo Usage { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? StandardPrice { get; init; } // Standard monthly price for current plan

    /// <summary>Scheduled cancellation — subscription will not renew at period end.</summary>
    public bool CancelAtPeriodEnd { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CancellationReason { get; init; }
}
