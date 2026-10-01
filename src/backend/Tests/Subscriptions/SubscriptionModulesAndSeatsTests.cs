using KuyumSmart.Domain.Subscriptions;
using static KuyumSmart.Tests.Subscriptions.SubscriptionTestFactory;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Covers module resolution (the flags the RFID / AI Studio gate reads) and the seat-count
/// guard that keeps active users from exceeding paid seats.
/// </summary>
public class SubscriptionModulesAndSeatsTests
{
    /// <summary>
    /// Core is a module like any other: a marketplace-only plan sells the online-orders screens without the
    /// counter, and a Core the plan never named would open the counter anyway.
    /// </summary>
    [Fact]
    public void GetEffectiveModules_IsExactlyThePlans_CoreIncludedOnlyWhenThePlanNamesIt()
    {
        var marketplaceOnly = Subscription.Create(1, Plan(TenantModules.Marketplace), BillingCycle.Monthly, Start, 1);

        Assert.Equal(TenantModules.Marketplace, marketplaceOnly.GetEffectiveModules());
    }

    [Fact]
    public void APlanCreatedWithoutCore_StaysWithoutCore_AndOneUpdatedToAddIt_HasIt()
    {
        var plan = SubscriptionPlan.Create("Pazar Yeri", TenantModules.Marketplace, 100m, null);
        Assert.Equal(TenantModules.Marketplace, plan.EnabledModules);

        plan.Update("Pazar Yeri + Temel", TenantModules.Marketplace | TenantModules.Core, 150m, null);
        Assert.Equal(TenantModules.Marketplace | TenantModules.Core, plan.EnabledModules);
    }

    [Fact]
    public void GetEffectiveModules_IncludesEveryPlanModule()
    {
        var sub = Subscription.Create(
            1,
            Plan(TenantModules.Core | TenantModules.Marketplace),
            BillingCycle.Monthly,
            Start,
            1
        );

        Assert.Equal(TenantModules.Core | TenantModules.Marketplace, sub.GetEffectiveModules());
    }

    [Fact]
    public void GetEffectiveModules_DoesNotInventModulesThePlanLacks()
    {
        var sub = Subscription.Create(1, Plan(TenantModules.Core), BillingCycle.Monthly, Start, 1);

        // The counter without the online orders — the Marketplace gate must therefore reject this tenant.
        Assert.False(sub.GetEffectiveModules().HasFlag(TenantModules.Marketplace));
    }

    [Fact]
    public void ChangeSeatCount_BelowCurrentActiveUsers_FailsAndLeavesSeatsUnchanged()
    {
        var sub = PaidMonthly(out _, seats: 5);

        var result = sub.ChangeSeatCount(newSeatCount: 2, currentActiveUsers: 3);

        Assert.True(result.IsFailure);
        Assert.Equal(5, sub.SeatCount);
    }

    [Fact]
    public void ChangeSeatCount_AtOrAboveActiveUsers_Succeeds()
    {
        var sub = PaidMonthly(out _, seats: 5);

        var result = sub.ChangeSeatCount(newSeatCount: 3, currentActiveUsers: 3);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, sub.SeatCount);
    }
}
