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

    /// <summary>Discount percentage applied to yearly billing renewals (e.g. 15 → 15% off).</summary>
    [Range(typeof(decimal), "0", "100", ErrorMessage = "YearlyDiscountPercentage must be between 0 and 100.")]
    public decimal YearlyDiscountPercentage { get; init; } = 15m;
}
