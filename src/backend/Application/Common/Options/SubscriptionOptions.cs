using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Subscription-wide configuration. Plan-specific limits and per-seat pricing
/// now live on the <c>SubscriptionPlan</c> entity in the database; only
/// cross-plan settings remain here.
/// </summary>
public sealed class SubscriptionOptions
{
    public const string SectionName = "Subscription";

    [Range(1, 30, ErrorMessage = "GracePeriodDays must be between 1 and 30.")]
    public required int GracePeriodDays { get; init; }

    [Range(1, 60, ErrorMessage = "SuspensionPeriodDays must be between 1 and 60.")]
    public required int SuspensionPeriodDays { get; init; }

    [Range(1, 90, ErrorMessage = "DefaultTrialDays must be between 1 and 90.")]
    public required int DefaultTrialDays { get; init; }

    /// <summary>
    /// Discount percentage applied to yearly billing renewals. The offer is "one month of twelve free"
    /// (pay 11, use 12), i.e. 100/12 ≈ 8.33%: at $100/month a yearly period is $1,100. The marketing
    /// site quotes the same figure, so change both together.
    /// </summary>
    [Range(typeof(decimal), "0", "100", ErrorMessage = "YearlyDiscountPercentage must be between 0 and 100.")]
    public decimal YearlyDiscountPercentage { get; init; } = 100m / 12m;
}
