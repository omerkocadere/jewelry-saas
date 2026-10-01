using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// A shop that registers itself is a jeweler buying the counter. Now that a plan may leave the counter out, the
/// cheapest active plan is not automatically one a new jeweler can work in — an online-orders-only plan is the
/// natural cheapest, and a trial on it would open with every counter screen locked.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DefaultRegistrationPlanTests(SqlServerFixture fixture)
{
    [RequiresDockerFact]
    public async Task ANewShop_StartsOnTheCheapestPlanWithTheCounter_NeverOnAnOnlineOrdersOnlyOne()
    {
        await using var db = fixture.CreateContext();
        // Plans are global and the container is shared: stand the other tests' plans down inside a transaction
        // that is never committed, so only this test's two plans are active.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.SubscriptionPlans.ExecuteUpdateAsync(p => p.SetProperty(x => x.IsActive, false));

        var onlineOnly = SubscriptionPlan.Create("Online only", TenantModules.Marketplace, 0m, null);
        var counter = SubscriptionPlan.Create("Counter", TenantModules.Core, 50m, null);
        db.SubscriptionPlans.AddRange(onlineOnly, counter);
        await db.SaveChangesAsync();

        var resolved = await db.ResolveDefaultActivePlanAsync(CancellationToken.None);

        Assert.True(resolved.IsSuccess);
        Assert.Equal(counter.Id, resolved.Value.Id);
    }
}
