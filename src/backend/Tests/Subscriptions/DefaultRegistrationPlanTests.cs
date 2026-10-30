using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// A tenant that registers itself is a jeweler buying the counter. Now that a plan may leave the counter out, the
/// first active plan is not automatically one a new jeweler can work in — on an online-orders-only plan a trial
/// would open with every counter screen locked. Plans carry no price to rank by, so the entry tier is the oldest
/// plan that has the counter.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DefaultRegistrationPlanTests(SqlServerFixture fixture)
{
    [RequiresDockerFact]
    public async Task ANewTenant_StartsOnTheOldestPlanWithTheCounter_NeverOnAnOnlineOrdersOnlyOne()
    {
        await using var db = fixture.CreateContext();
        // Plans are global and the container is shared: stand the other tests' plans down inside a transaction
        // that is never committed, so only this test's two plans are active.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.SubscriptionPlans.ExecuteUpdateAsync(p => p.SetProperty(x => x.IsActive, false));

        // Saved one at a time, the online-orders-only plan first: it is the older of the two and still not the answer.
        var onlineOnly = SubscriptionPlan.Create("Online only", TenantModules.Marketplace, null);
        db.SubscriptionPlans.Add(onlineOnly);
        await db.SaveChangesAsync();
        var counter = SubscriptionPlan.Create("Counter", TenantModules.Core, null);
        var laterCounter = SubscriptionPlan.Create(
            "Counter and online",
            TenantModules.Core | TenantModules.Marketplace,
            null
        );
        db.SubscriptionPlans.Add(counter);
        await db.SaveChangesAsync();
        db.SubscriptionPlans.Add(laterCounter);
        await db.SaveChangesAsync();

        var resolved = await db.ResolveDefaultActivePlanAsync(CancellationToken.None);

        Assert.True(resolved.IsSuccess);
        Assert.Equal(counter.Id, resolved.Value.Id);
    }
}
