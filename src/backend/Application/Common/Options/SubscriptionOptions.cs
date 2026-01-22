using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Subscription configuration options for all plans and features
/// </summary>
public sealed class SubscriptionOptions
{
    public const string SectionName = "Subscription";

    public required int GracePeriodDays { get; init; }
    public required int SuspensionPeriodDays { get; init; }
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
    public required int MaxUsers { get; init; }
    public required int MaxProducts { get; init; }
    public required int MaxStores { get; init; }
    public required string[] Features { get; init; }

    public bool HasFeature(string feature) => Features.Contains(feature, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Pricing configuration for all subscription plans
/// </summary>
public sealed class PlanPricingOptions
{
    public required decimal BasicMonthly { get; init; }
    public required decimal ProMonthly { get; init; }
    public required decimal EnterpriseMonthly { get; init; }
    public required decimal YearlyDiscountPercentage { get; init; }
}
