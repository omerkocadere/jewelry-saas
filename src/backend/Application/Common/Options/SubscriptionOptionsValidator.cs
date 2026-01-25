using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Validates SubscriptionOptions configuration at startup.
/// If validation fails, application will not start.
/// </summary>
public sealed class SubscriptionOptionsValidator : IValidateOptions<SubscriptionOptions>
{
    public ValidateOptionsResult Validate(string? name, SubscriptionOptions options)
    {
        var errors = new List<string>();

        // Grace period validation
        if (options.GracePeriodDays <= 0)
        {
            errors.Add($"{nameof(options.GracePeriodDays)} must be greater than 0.");
        }

        if (options.SuspensionPeriodDays <= 0)
        {
            errors.Add($"{nameof(options.SuspensionPeriodDays)} must be greater than 0.");
        }

        if (options.DefaultTrialDays <= 0)
        {
            errors.Add($"{nameof(options.DefaultTrialDays)} must be greater than 0.");
        }

        // Plan limits validation
        ValidatePlanLimits(options.Basic, SubscriptionPlan.Basic, errors);
        ValidatePlanLimits(options.Pro, SubscriptionPlan.Pro, errors);
        ValidatePlanLimits(options.Enterprise, SubscriptionPlan.Enterprise, errors);

        // Pricing validation
        if (options.Pricing.BasicMonthly <= 0)
        {
            errors.Add($"{nameof(options.Pricing)}.{nameof(options.Pricing.BasicMonthly)} must be greater than 0.");
        }

        if (options.Pricing.ProMonthly <= 0)
        {
            errors.Add($"{nameof(options.Pricing)}.{nameof(options.Pricing.ProMonthly)} must be greater than 0.");
        }

        if (options.Pricing.EnterpriseMonthly <= 0)
        {
            errors.Add(
                $"{nameof(options.Pricing)}.{nameof(options.Pricing.EnterpriseMonthly)} must be greater than 0."
            );
        }

        if (options.Pricing.YearlyDiscountPercentage is < 0 or > 100)
        {
            errors.Add(
                $"{nameof(options.Pricing)}.{nameof(options.Pricing.YearlyDiscountPercentage)} must be between 0 and 100."
            );
        }

        // Logical pricing validation
        if (options.Pricing.ProMonthly <= options.Pricing.BasicMonthly)
        {
            errors.Add($"{SubscriptionPlan.Pro} plan price must be higher than {SubscriptionPlan.Basic} plan price.");
        }

        if (options.Pricing.EnterpriseMonthly <= options.Pricing.ProMonthly)
        {
            errors.Add(
                $"{SubscriptionPlan.Enterprise} plan price must be higher than {SubscriptionPlan.Pro} plan price."
            );
        }

        return errors.Count > 0 ? ValidateOptionsResult.Fail(errors) : ValidateOptionsResult.Success;
    }

    private static void ValidatePlanLimits(PlanLimitsOptions limits, SubscriptionPlan plan, List<string> errors)
    {
        // -1 = unlimited is valid
        if (limits.MaxUsers is not -1 and < 1)
        {
            errors.Add($"{plan}.MaxUsers must be -1 (unlimited) or greater than 0.");
        }

        if (limits.MaxProducts is not -1 and < 1)
        {
            errors.Add($"{plan}.MaxProducts must be -1 (unlimited) or greater than 0.");
        }

        if (limits.MaxStores is not -1 and < 1)
        {
            errors.Add($"{plan}.MaxStores must be -1 (unlimited) or greater than 0.");
        }

        if (limits.Features.Length == 0)
        {
            errors.Add($"{plan}.Features must contain at least one feature.");
        }
    }
}
