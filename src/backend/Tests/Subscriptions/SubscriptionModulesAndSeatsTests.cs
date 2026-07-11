using KuyumSmart.Domain.Subscriptions;
using static KuyumSmart.Tests.Subscriptions.SubscriptionTestFactory;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Covers module resolution (the flags the RFID / AI Studio gate reads) and the seat-count
/// guard that keeps active users from exceeding paid seats.
/// </summary>
public class SubscriptionModulesAndSeatsTests
{
    [Fact]
    public void GetEffectiveModules_AlwaysIncludesCore_EvenOnAnEmptyPlan()
    {
        var sub = Subscription.Create(1, Plan(TenantModules.None), BillingCycle.Monthly, Start, 1);

        Assert.True(sub.GetEffectiveModules().HasFlag(TenantModules.Core));
    }

    [Fact]
    public void GetEffectiveModules_IncludesEveryPlanModule()
    {
        var sub = Subscription.Create(
            1,
            Plan(TenantModules.AiStudio | TenantModules.Rfid),
            BillingCycle.Monthly,
            Start,
            1
        );

        var modules = sub.GetEffectiveModules();

        Assert.True(modules.HasFlag(TenantModules.AiStudio));
        Assert.True(modules.HasFlag(TenantModules.Rfid));
        Assert.True(modules.HasFlag(TenantModules.Core));
    }

    [Fact]
    public void GetEffectiveModules_DoesNotInventModulesThePlanLacks()
    {
        var sub = Subscription.Create(1, Plan(TenantModules.AiStudio), BillingCycle.Monthly, Start, 1);

        // The plan has AiStudio but not Rfid — the RFID gate must therefore reject this tenant.
        Assert.False(sub.GetEffectiveModules().HasFlag(TenantModules.Rfid));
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
