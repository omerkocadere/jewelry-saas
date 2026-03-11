using System.ComponentModel.DataAnnotations;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Subscription configuration options for all plans and features
/// </summary>
public sealed class SubscriptionOptions
{
    public const string SectionName = "Subscription";

    [Range(1, 30, ErrorMessage = "GracePeriodDays must be between 1 and 30.")]
    public required int GracePeriodDays { get; init; }

    [Range(1, 30, ErrorMessage = "SuspensionPeriodDays must be between 1 and 30.")]
    public required int SuspensionPeriodDays { get; init; }

    [Range(1, 60, ErrorMessage = "DefaultTrialDays must be between 1 and 60.")]
    public required int DefaultTrialDays { get; init; }

    public required PlanLimitsOptions Basic { get; init; }
    public required PlanLimitsOptions Pro { get; init; }
    public required PlanLimitsOptions Enterprise { get; init; }

    public required PlanPricingOptions Pricing { get; init; }

    /// <summary>
    /// Get limits for a specific plan
    /// </summary>
    public PlanLimitsOptions GetLimitsForPlan(SubscriptionPlan plan) =>
        plan switch
        {
            SubscriptionPlan.Basic => Basic,
            SubscriptionPlan.Pro => Pro,
            SubscriptionPlan.Enterprise => Enterprise,
            _ => throw new ArgumentOutOfRangeException(nameof(plan), plan, "Invalid subscription plan"),
        };

    /// <summary>
    /// Get monthly price for a specific plan
    /// </summary>
    public decimal GetMonthlyPrice(SubscriptionPlan plan) =>
        plan switch
        {
            SubscriptionPlan.Basic => Pricing.BasicMonthly,
            SubscriptionPlan.Pro => Pricing.ProMonthly,
            SubscriptionPlan.Enterprise => Pricing.EnterpriseMonthly,
            _ => throw new ArgumentOutOfRangeException(nameof(plan), plan, "Invalid subscription plan"),
        };
}

/// <summary>
/// Limits and features for a specific subscription plan
/// </summary>
public sealed class PlanLimitsOptions
{
    [Range(1, 100, ErrorMessage = "MaxUsers must be between 1 and 100.")]
    public required int MaxUsers { get; init; }

    [Range(1, 1_000_000, ErrorMessage = "MaxProducts must be between 1 and 1000000.")]
    public required int MaxProducts { get; init; }

    [Range(1, 1000, ErrorMessage = "MaxStores must be between 1 and 1000.")]
    public required int MaxStores { get; init; }

    public required string[] Features { get; init; }

    public bool HasFeature(string feature) => Features.Contains(feature, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Pricing configuration for all subscription plans
/// </summary>
public sealed class PlanPricingOptions
{
    [Range(0, 1_000_000, ErrorMessage = "BasicMonthly must be >= 0.")]
    public required decimal BasicMonthly { get; init; }

    [Range(0, 1_000_000, ErrorMessage = "ProMonthly must be >= 0.")]
    public required decimal ProMonthly { get; init; }

    [Range(0, 1_000_000, ErrorMessage = "EnterpriseMonthly must be >= 0.")]
    public required decimal EnterpriseMonthly { get; init; }

    [Range(0, 20, ErrorMessage = "YearlyDiscountPercentage must be between 0 and 20.")]
    public required decimal YearlyDiscountPercentage { get; init; }
}
