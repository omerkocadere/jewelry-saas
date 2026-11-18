using FluentValidation.TestHelper;
using KuyumSmart.Application.SubscriptionPlans.Create;
using KuyumSmart.Application.SubscriptionPlans.Update;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Core stopped being implied, so a plan can now be saved that opens no screen at all. Every plan must open the
/// counter (Core), the online orders (Marketplace), the order panel (OrderTracking), or any of them together.
/// </summary>
public class PlanProductAreaTests
{
    private static readonly CreateSubscriptionPlanCommandValidator Create = new(new FakeLocalizer());
    private static readonly UpdateSubscriptionPlanCommandValidator Update = new(new FakeLocalizer());

    [Theory]
    [InlineData(TenantModules.Core)]
    [InlineData(TenantModules.Marketplace)]
    [InlineData(TenantModules.Core | TenantModules.Marketplace)]
    public void APlanOpeningTheCounterOrTheOnlineOrders_IsAccepted(TenantModules modules)
    {
        Create
            .TestValidate(new CreateSubscriptionPlanCommand("Plan", modules.Split(), null))
            .ShouldNotHaveAnyValidationErrors();
        Update
            .TestValidate(new UpdateSubscriptionPlanCommand(1, "Plan", modules.Split(), null))
            .ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>Nothing ticked, or only the name of nothing — both are a plan that opens no screen.</summary>
    [Theory]
    [MemberData(nameof(Neither))]
    public void APlanOpeningNeither_IsRefused(TenantModules[] modules)
    {
        Create
            .TestValidate(new CreateSubscriptionPlanCommand("Plan", modules, null))
            .ShouldHaveValidationErrorFor(x => x.EnabledModules);
        Update
            .TestValidate(new UpdateSubscriptionPlanCommand(1, "Plan", modules, null))
            .ShouldHaveValidationErrorFor(x => x.EnabledModules);
    }

    public static TheoryData<TenantModules[]> Neither =>
        new() { Array.Empty<TenantModules>(), new[] { TenantModules.None } };

    /// <summary>The wire carries one name per module, and a plan stores them as one value — both ways, losing nothing.</summary>
    [Fact]
    public void Modules_GoToTheWireAsNames_AndComeBackAsOneValue()
    {
        const TenantModules both = TenantModules.Core | TenantModules.Marketplace;

        Assert.Equal([TenantModules.Core, TenantModules.Marketplace], both.Split());
        Assert.Empty(TenantModules.None.Split());
        Assert.Equal(both, both.Split().Combine());
        Assert.Equal(TenantModules.None, Array.Empty<TenantModules>().Combine());
    }

    /// <summary>The validators speak to the tenant; the plan itself holds the rule for every other way in — the seeder's.</summary>
    [Fact]
    public void APlanOpeningNeither_CannotBeMade()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SubscriptionPlan.Create("Plan", TenantModules.None, null));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SubscriptionPlan.Create("Plan", TenantModules.Core, null).Update("Plan", TenantModules.None, null)
        );
    }
}
