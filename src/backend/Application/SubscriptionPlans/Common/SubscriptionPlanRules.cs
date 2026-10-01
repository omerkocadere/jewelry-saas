using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.SubscriptionPlans.Common;

/// <summary>What a plan is made of — the fields creating one and editing one both send.</summary>
public interface ISubscriptionPlanFields
{
    string Name { get; }

    /// <summary>The modules the plan opens, one name each: the counter (Core), the online orders (Marketplace), or both.</summary>
    IReadOnlyList<TenantModules> EnabledModules { get; }

    decimal PricePerSeat { get; }

    int? DefaultProductLimit { get; }
}

/// <summary>The rules every <see cref="ISubscriptionPlanFields"/> command shares — written once, so create and edit cannot drift.</summary>
internal static class SubscriptionPlanRules
{
    public static void ApplySubscriptionPlanRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : ISubscriptionPlanFields
    {
        validator
            .RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100)
            .WithMessage(localizer["Validation.SubscriptionPlan.Name.Required"])
            .WithName(localizer["PropertyName.Name"]);

        validator
            .RuleFor(x => x.PricePerSeat)
            .GreaterThan(0m)
            .WithMessage(localizer["Validation.Subscription.Price.Invalid"])
            .WithName(localizer["PropertyName.PricePerSeat"]);

        validator
            .RuleFor(x => x.DefaultProductLimit)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.ProductLimit.Invalid"])
            .WithName(localizer["PropertyName.ProductLimit"])
            .When(x => x.DefaultProductLimit.HasValue);

        // Core is not implied: a plan must open the counter, the online orders, or both — or it opens no screen.
        validator
            .RuleFor(x => x.EnabledModules)
            .Must(modules => modules is not null && modules.Combine() != TenantModules.None)
            .WithMessage(localizer["Validation.SubscriptionPlan.Modules.NoProductArea"])
            .WithName(localizer["PropertyName.Modules"]);

        validator.RuleForEach(x => x.EnabledModules).IsInEnum().WithName(localizer["PropertyName.Modules"]);
    }
}
