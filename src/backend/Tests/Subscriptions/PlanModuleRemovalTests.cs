using KuyumSmart.Application.Common.Services;
using KuyumSmart.Application.SubscriptionPlans.Update;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// A plan edit reaches every tenant on the plan at once. Adding a module is a gift; taking one away closes those
/// screens for every one of them — one unticked box locking a whole customer base out of its counter. So a plan in
/// use can gain modules and never lose them; a downgrade is a new plan and a move, one tenant at a time.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class PlanModuleRemovalTests(SqlServerFixture fixture)
{
    private sealed class NoPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    private static UpdateSubscriptionPlanCommandHandler Handler(
        Application.Common.Interfaces.IApplicationDbContext db
    ) =>
        new(
            db,
            new SubscriptionStatusChangeNotifier(
                new NoPublisher(),
                NullLogger<SubscriptionStatusChangeNotifier>.Instance
            )
        );

    private static UpdateSubscriptionPlanCommand Edit(SubscriptionPlan plan, TenantModules modules) =>
        new(plan.Id, plan.Name, modules.Split(), plan.DefaultProductLimit);

    [RequiresDockerFact]
    public async Task APlanInUse_CanGainAModule_ButNeverLoseOne()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();

        var plan = SubscriptionPlan.Create(
            $"Both {Guid.NewGuid():N}",
            TenantModules.Core | TenantModules.Marketplace,
            null
        );
        var tenant = new Tenant { Name = "Goldman" };
        db.AddRange(plan, tenant);
        await db.SaveChangesAsync();
        db.Subscriptions.Add(
            Subscription.Create(tenant.Id, plan, BillingCycle.Monthly, new DateOnly(2026, 10, 1), seatCount: 2)
        );
        await db.SaveChangesAsync();

        var dropped = await Handler(db).Handle(Edit(plan, TenantModules.Marketplace), CancellationToken.None);

        Assert.True(dropped.IsFailure);
        Assert.Equal("SubscriptionPlan.Update.ModuleInUse", dropped.Error.Code);
        db.ChangeTracker.Clear();
        Assert.Equal(
            TenantModules.Core | TenantModules.Marketplace,
            (await db.SubscriptionPlans.SingleAsync(p => p.Id == plan.Id)).EnabledModules
        );
    }

    [RequiresDockerFact]
    public async Task APlanNobodyIsOn_CanBeReshapedFreely()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();

        var plan = SubscriptionPlan.Create(
            $"Spare {Guid.NewGuid():N}",
            TenantModules.Core | TenantModules.Marketplace,
            null
        );
        db.Add(plan);
        await db.SaveChangesAsync();

        var result = await Handler(db).Handle(Edit(plan, TenantModules.Marketplace), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [RequiresDockerFact]
    public async Task APlanInUse_GainingAModule_IsAccepted()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();

        var plan = SubscriptionPlan.Create($"Counter {Guid.NewGuid():N}", TenantModules.Core, null);
        var tenant = new Tenant { Name = "Goldman" };
        db.AddRange(plan, tenant);
        await db.SaveChangesAsync();
        db.Subscriptions.Add(
            Subscription.Create(tenant.Id, plan, BillingCycle.Monthly, new DateOnly(2026, 10, 1), seatCount: 2)
        );
        await db.SaveChangesAsync();

        var result = await Handler(db)
            .Handle(Edit(plan, TenantModules.Core | TenantModules.Marketplace), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }
}
