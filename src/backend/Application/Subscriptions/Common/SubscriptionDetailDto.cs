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

    /// <summary>Flat per-month negotiated discount (0 if none). In same currency as <see cref="EffectivePricePerSeat"/>.</summary>
    public required decimal MonthlyDiscount { get; init; }
    public int? ProductLimitOverride { get; init; }

    public required List<SubscriptionPeriodDto> Periods { get; init; }
    public required List<PaymentDto> Payments { get; init; }

    public required SubscriptionStatus CurrentStatus { get; init; }
    public required AccessLevel AccessLevel { get; init; }

    /// <summary>Days until the current status changes — paid period end (Active), grace end (Overdue),
    /// or suspension end (Suspended); null when Inactive. Same snapshot value the tenant list and the
    /// global banner show, so all three stay consistent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DaysRemaining { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? PaidUntilDate { get; init; }

    /// <summary>
    /// Start date the next paid period would use under fair billing — server-computed, the single source
    /// of truth shared with <c>RecordPaymentCommand</c>. The client payment preview reads this instead of
    /// re-deriving the grace/forgiveness rule, so it can never drift from what a payment actually does.
    /// </summary>
    public required DateOnly NextPeriodStartDate { get; init; }

    /// <summary>True when the next period is a fresh start (grace expired, gap forgiven) rather than a seamless continuation.</summary>
    public required bool IsNextPeriodFreshStart { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SubscriptionPeriodDto? CurrentPeriod { get; init; }

    public required UsageInfoDto Usage { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? StandardPrice { get; init; }

    /// <summary>Net monthly amount actually charged (gross monthly minus <see cref="MonthlyDiscount"/>, floored at 0).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? MonthlyNet { get; init; }

    /// <summary>
    /// What one standard (non-supplementary) period costs right now, yearly discount included — the
    /// per-period amount <c>RecordPaymentCommand</c> charges. The payment form multiplies it by the
    /// chosen period count instead of re-deriving the discount, so the two can never drift.
    /// </summary>
    public required decimal StandardPeriodAmount { get; init; }

    public bool CancelAtPeriodEnd { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CancellationReason { get; init; }

    /// <summary>True when the tenant has been granted VIP status, bypassing all subscription enforcement.</summary>
    public bool IsVip { get; init; }
}
