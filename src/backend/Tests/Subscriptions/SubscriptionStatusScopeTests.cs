using System.Collections.Concurrent;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.SubscriptionPlans.Update;
using KuyumSmart.Application.Subscriptions.Cancel;
using KuyumSmart.Application.Subscriptions.ChangeSeatCount;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Subscriptions.Create;
using KuyumSmart.Application.Subscriptions.GetByTenant;
using KuyumSmart.Application.Subscriptions.GetUsage;
using KuyumSmart.Application.Subscriptions.RecordPayment;
using KuyumSmart.Application.Subscriptions.UndoCancellation;
using KuyumSmart.Application.Subscriptions.Update;
using KuyumSmart.Application.Tenants.GetAll;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Infrastructure.Services.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using Mapster;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// A shop's subscription is read for the shop the caller names, whoever the caller is: the shop itself, the platform
/// that manages every shop, or a job that has said nothing about whose rows it reads.
/// </summary>
/// <remarks>
/// <para><b>The status cache.</b> One entry per shop, read by the subscription gate and the module gate for the shop's
/// own users. A caller whose scope is not that shop and that computed the status through its own filter would cache
/// "no subscription" under the shop's key, and lock the shop out until midnight.</para>
///
/// <para><b>The platform's screens and guards.</b> Each reads the shop it names in the platform scope, the whole
/// handler: a guard that counted through the filter would read nothing and let the change through. Each seeds a second
/// shop, so a read that forgot the shop it names shows too.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SubscriptionStatusScopeTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 9, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private static readonly SubscriptionOptions Terms = new()
    {
        GracePeriodDays = 7,
        SuspensionPeriodDays = 30,
        DefaultTrialDays = 30,
    };

    /// <summary>The subscription screen maps its periods through Mapster's global settings, which the app fills at startup.</summary>
    static SubscriptionStatusScopeTests() => TypeAdapterConfig.GlobalSettings.Scan(typeof(PlanInfoDto).Assembly);

    [RequiresDockerFact]
    public async Task A_platform_caller_never_caches_a_shop_as_inactive()
    {
        var (shop, plan) = await PayingShopAsync();
        await using var services = StatusServices();
        var runner = services.GetRequiredService<IDataScopeRunner>();

        var told = await runner.InPlatformAsync(platform => StatusOf(platform, shop));
        var cached = await runner.InShopAsync(shop, own => StatusOf(own, shop));

        AssertPaidUp(told, plan);
        AssertPaidUp(cached, plan);
    }

    /// <remarks>The job's scope is left unset, as it is for work no runner opened.</remarks>
    [RequiresDockerFact]
    public async Task A_job_without_a_scope_never_caches_a_shop_as_inactive()
    {
        var (shop, plan) = await PayingShopAsync();
        await using var services = StatusServices();

        SubscriptionStatusDto told;
        await using (var job = services.CreateAsyncScope())
            told = await StatusOf(job.ServiceProvider, shop);
        var cached = await services
            .GetRequiredService<IDataScopeRunner>()
            .InShopAsync(shop, own => StatusOf(own, shop));

        AssertPaidUp(told, plan);
        AssertPaidUp(cached, plan);
    }

    /// <summary>
    /// The platform's list of shops: one without a subscription row is listed as having none, and found by the
    /// "inactive" filter it is shown under; a paying one beside it shows its own plan, people, stores and MASAK switch.
    /// </summary>
    [RequiresDockerFact]
    public async Task GetAllTenants_lists_a_shop_without_a_subscription_row()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var name = $"Listed {Guid.NewGuid():N}";
        var bare = new Tenant { Name = $"{name} bare" };
        db.Tenants.Add(bare);
        var plan = await PlanAsync(db);
        var paying = await PayingShopAsync(db, plan, name: $"{name} paying");
        db.Stores.Add(new Store { TenantId = paying, Name = "Vitrin" });
        db.TenantSettings.Add(new TenantSettings { TenantId = paying, ComplianceEnabled = false });
        AddUsers(db, paying, count: 2);
        await db.SaveChangesAsync();

        var handler = new GetAllTenantsQueryHandler(
            db,
            new UserStatisticsService(db),
            new FixedTimeProvider(Now),
            Options.Create(Terms)
        );

        var listed = await handler.Handle(new GetAllTenantsQuery { SearchTerm = name }, CancellationToken.None);
        var inactive = await handler.Handle(
            new GetAllTenantsQuery { SearchTerm = name, SubscriptionStatus = SubscriptionStatus.Inactive },
            CancellationToken.None
        );

        Assert.True(listed.IsSuccess, listed.IsFailure ? listed.Error.Code : null);
        var none = Assert.Single(listed.Value.Items, t => t.Id == bare.Id).Subscription;
        Assert.Equal(SubscriptionStatus.Inactive, none.Status);
        Assert.Equal(AccessLevel.PaymentOnly, none.AccessLevel);
        Assert.Null(none.Plan);
        var shop = Assert.Single(listed.Value.Items, t => t.Id == paying);
        Assert.Equal(SubscriptionStatus.Active, shop.Subscription.Status);
        Assert.Equal(plan.Name, shop.Subscription.Plan?.PlanName);
        Assert.Equal((2, 1), (shop.UserCount, shop.StoreCount));
        Assert.False(shop.ComplianceEnabled);
        Assert.Equal([bare.Id], inactive.Value.Items.Select(t => t.Id));
    }

    /// <summary>
    /// Three people work in the shop, one more has left: two seats are refused, four are given, though the other shop
    /// and every shop the shared database holds have people of their own.
    /// </summary>
    [RequiresDockerFact]
    public async Task Seat_count_cannot_go_below_active_users_from_platform()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await PlanAsync(db);
        var shop = await PayingShopAsync(db, plan, seats: 3);
        var another = await PayingShopAsync(db, plan, seats: 5);
        AddUsers(db, shop, count: 3);
        AddUsers(db, shop, count: 1, deleted: true);
        AddUsers(db, another, count: 5);
        await db.SaveChangesAsync();
        var handler = new ChangeSeatCountCommandHandler(db, new SubscriptionLimitService(db), Notifier());

        var refused = await handler.Handle(new ChangeSeatCountCommand(shop, 2), CancellationToken.None);
        var given = await handler.Handle(new ChangeSeatCountCommand(shop, 4), CancellationToken.None);

        Assert.Equal("Subscription.Seats.BelowActiveUsers", refused.Error.Code);
        Assert.Equal([3, 2], refused.Error.MessageArgs!);
        Assert.True(given.IsSuccess, given.IsFailure ? given.Error.Code : null);
        db.ChangeTracker.Clear();
        Assert.Equal(4, await SeatsOfAsync(db, shop));
        Assert.Equal(5, await SeatsOfAsync(db, another));
    }

    /// <summary>
    /// Two shops are on the plan: taking a module away is refused, counting both, and adding one tells both their cached
    /// status is stale, and no shop on another plan.
    /// </summary>
    [RequiresDockerFact]
    public async Task Module_in_use_guard_counts_shops_on_the_plan_from_platform()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await PlanAsync(db);
        var shop = await PayingShopAsync(db, plan);
        var another = await PayingShopAsync(db, plan);
        var elsewhere = await PayingShopAsync(db, await PlanAsync(db));
        var notified = new Notified();
        var handler = new UpdateSubscriptionPlanCommandHandler(db, Notifier(notified));

        var removed = await handler.Handle(
            new UpdateSubscriptionPlanCommand(plan.Id, plan.Name, [TenantModules.Core], plan.DefaultProductLimit),
            CancellationToken.None
        );
        var added = await handler.Handle(
            new UpdateSubscriptionPlanCommand(
                plan.Id,
                plan.Name,
                [TenantModules.Core, TenantModules.Marketplace, TenantModules.OrderTracking],
                plan.DefaultProductLimit
            ),
            CancellationToken.None
        );

        Assert.Equal("SubscriptionPlan.Update.ModuleInUse", removed.Error.Code);
        Assert.Equal([2], removed.Error.MessageArgs!);
        Assert.True(added.IsSuccess, added.IsFailure ? added.Error.Code : null);
        Assert.Equal([shop, another], notified.Shops.Order());
        Assert.DoesNotContain(elsewhere, notified.Shops);
    }

    /// <summary>
    /// The subscription screen and its usage box, for the shop the platform names and for the shop's own admin: the
    /// named shop's payments, people, pieces and stores, none of the other shop's.
    /// </summary>
    [RequiresDockerFact]
    public async Task Subscription_detail_and_usage_read_the_named_shop()
    {
        var (shop, plan) = await PayingShopAsync(paid: 250m, seats: 4);
        var (another, _) = await PayingShopAsync(paid: 900m);
        await ShopSeed.UserAsync(fixture, shop, Roles.TenantAdmin);
        await ShopSeed.UserAsync(fixture, shop, Roles.StoreStaff);
        await ShopSeed.UserAsync(fixture, another, Roles.TenantAdmin);
        await ShopSeed.ProductsAsync(fixture, shop, 2);
        await ShopSeed.ProductsAsync(fixture, another, 3);
        try
        {
            var superAdmin = FakeCurrentUser.SuperAdmin();
            await using (var platform = fixture.CreateContext(superAdmin))
            {
                AssertNamedShop(await DetailAsync(platform, superAdmin, shop), plan);
                AssertNamedShop(await UsageAsync(platform, superAdmin, shop), plan);
            }

            // The shop's own admin is pinned to the shop, whatever it names.
            var owner = FakeCurrentUser.OnTenant(shop);
            await using var own = fixture.CreateContext(owner);
            AssertNamedShop(await DetailAsync(own, owner, another), plan);
            AssertNamedShop(await UsageAsync(own, owner, another), plan);
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, another);
        }

        static void AssertNamedShop(UsageInfoDto usage, SubscriptionPlan plan)
        {
            Assert.Equal((2, 2, 1), (usage.UserCount, usage.ProductCount, usage.StoreCount));
            Assert.Equal(4, usage.Limits.SeatCount);
            Assert.Equal(plan.Name, usage.Plan.PlanName);
        }
    }

    /// <summary>
    /// The platform's subscription commands find the shop they name, and change it alone: a second subscription is
    /// refused, the cancellation is scheduled and undone, the seats are changed, and a payment is recorded once. Pressed
    /// twice it is refused, without a reference by the short window and with one by the reference, which another shop
    /// may use too.
    /// </summary>
    [RequiresDockerFact]
    public async Task Subscription_commands_find_the_named_shop_from_platform()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await PlanAsync(db);
        var shop = await PayingShopAsync(db, plan, seats: 2);
        var another = await PayingShopAsync(db, plan, seats: 2);
        var reference = $"R{Guid.NewGuid():N}"[..20];
        db.Payments.Add(
            new Payment
            {
                TenantId = another,
                Amount = 80m,
                PaidAt = Now,
                PaymentMethod = PaymentMethod.Manual,
                TransactionReference = reference,
            }
        );
        await db.SaveChangesAsync();
        var notifier = Notifier();
        var limits = new SubscriptionLimitService(db);
        var clock = new FixedTimeProvider(Now);
        var payments = new RecordPaymentCommandHandler(
            db,
            Options.Create(Terms),
            notifier,
            clock,
            NullLogger<RecordPaymentCommandHandler>.Instance
        );
        RecordPaymentCommand Payment(decimal amount, string? withReference = null) =>
            new(shop, PeriodCount: 1, IsSupplementary: false, PaymentMethod.Manual, amount, withReference);

        var twice = await new CreateSubscriptionCommandHandler(db, Options.Create(Terms), notifier, clock).Handle(
            new CreateSubscriptionCommand(
                shop,
                plan.Id,
                BillingCycle.Monthly,
                SeatCount: 2,
                ProductLimitOverride: null
            ),
            CancellationToken.None
        );
        var cancelled = await new CancelSubscriptionCommandHandler(db, notifier).Handle(
            new CancelSubscriptionCommand(shop, "Kapanıyor"),
            CancellationToken.None
        );
        var cancelledFlag = await CancelledAsync(db, shop);
        var undone = await new UndoCancellationCommandHandler(db, notifier).Handle(
            new UndoCancellationCommand(shop),
            CancellationToken.None
        );
        var updated = await new UpdateSubscriptionCommandHandler(db, limits, notifier).Handle(
            new UpdateSubscriptionCommand(shop, null, null, NewSeatCount: 6, ProductLimitOverride: null),
            CancellationToken.None
        );
        var paid = await payments.Handle(Payment(75m), CancellationToken.None);
        var paidAgain = await payments.Handle(Payment(75m), CancellationToken.None);
        var referenced = await payments.Handle(Payment(80m, reference), CancellationToken.None);
        var referencedAgain = await payments.Handle(Payment(80m, reference), CancellationToken.None);

        Assert.Equal(SubscriptionErrors.TenantAlreadyHasSubscription.Code, twice.Error.Code);
        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Code : null);
        Assert.True(cancelledFlag);
        Assert.True(undone.IsSuccess, undone.IsFailure ? undone.Error.Code : null);
        Assert.True(updated.IsSuccess, updated.IsFailure ? updated.Error.Code : null);
        Assert.True(paid.IsSuccess, paid.IsFailure ? paid.Error.Code : null);
        Assert.Equal(SubscriptionErrors.DuplicatePayment.Code, paidAgain.Error.Code);
        Assert.True(referenced.IsSuccess, referenced.IsFailure ? referenced.Error.Code : null);
        Assert.Equal(SubscriptionErrors.DuplicateTransactionReference.Code, referencedAgain.Error.Code);
        db.ChangeTracker.Clear();
        Assert.False(await CancelledAsync(db, shop));
        Assert.Equal(6, await SeatsOfAsync(db, shop));
        Assert.Equal(3, await PeriodsOfAsync(db, shop));
        Assert.False(await CancelledAsync(db, another));
        Assert.Equal(2, await SeatsOfAsync(db, another));
        Assert.Equal(1, await PeriodsOfAsync(db, another));
    }

    // ---- The status cache ------------------------------------------------------------------------------------------

    /// <summary>The status service as the app wires it, on the fixture's database, with a cache of its own.</summary>
    private ServiceProvider StatusServices() =>
        FixtureServices.Create(
            fixture,
            services =>
            {
                services.AddHybridCache();
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now));
                services.AddSingleton(Options.Create(Terms));
                services.AddScoped<ISubscriptionStatusService, CachedSubscriptionStatusService>();
            }
        );

    private static Task<SubscriptionStatusDto> StatusOf(IServiceProvider services, int shop) =>
        services.GetRequiredService<ISubscriptionStatusService>().GetStatusAsync(shop);

    private static void AssertPaidUp(SubscriptionStatusDto status, SubscriptionPlan plan)
    {
        Assert.Equal(SubscriptionStatus.Active, status.Status);
        Assert.Equal(AccessLevel.Full, status.AccessLevel);
        Assert.Equal(plan.Id, status.Plan?.PlanId);
    }

    // ---- The subscription screen -----------------------------------------------------------------------------------

    private static async Task<UsageInfoDto> DetailAsync(ApplicationDbContext db, ICurrentUser caller, int shop)
    {
        var detail = await new GetSubscriptionByTenantQueryHandler(
            db,
            Options.Create(Terms),
            caller,
            new SubscriptionLimitService(db),
            new FixedTimeProvider(Now)
        ).Handle(new GetSubscriptionByTenantQuery(shop), CancellationToken.None);

        Assert.True(detail.IsSuccess, detail.IsFailure ? detail.Error.Code : null);
        Assert.Equal(SubscriptionStatus.Active, detail.Value!.CurrentStatus);
        Assert.Equal(250m, Assert.Single(detail.Value.Payments).Amount);
        return detail.Value.Usage;
    }

    private static async Task<UsageInfoDto> UsageAsync(ApplicationDbContext db, ICurrentUser caller, int shop)
    {
        var usage = await new GetUsageQueryHandler(db, new SubscriptionLimitService(db), caller).Handle(
            new GetUsageQuery(shop),
            CancellationToken.None
        );

        Assert.True(usage.IsSuccess, usage.IsFailure ? usage.Error.Code : null);
        return usage.Value;
    }

    // ---- Seeds -----------------------------------------------------------------------------------------------------

    /// <summary>A shop paid up for this month on a plan of its own, saved for good: the work under test opens its own contexts.</summary>
    private async Task<(int Shop, SubscriptionPlan Plan)> PayingShopAsync(decimal paid = 100m, int seats = 2)
    {
        await using var db = fixture.CreateContext(DataScope.Platform);
        var plan = await PlanAsync(db);
        return (await PayingShopAsync(db, plan, seats, paid), plan);
    }

    private static async Task<SubscriptionPlan> PlanAsync(
        ApplicationDbContext db,
        TenantModules modules = TenantModules.Core | TenantModules.Marketplace
    )
    {
        var plan = SubscriptionPlan.Create($"Plan {Guid.NewGuid():N}", modules, null);
        db.SubscriptionPlans.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }

    /// <summary>A shop on <paramref name="plan"/>, paid up for this month.</summary>
    private static async Task<int> PayingShopAsync(
        ApplicationDbContext db,
        SubscriptionPlan plan,
        int seats = 2,
        decimal paid = 100m,
        string? name = null
    )
    {
        var shop = new Tenant { Name = name ?? $"Scope {Guid.NewGuid():N}" };
        db.Tenants.Add(shop);
        await db.SaveChangesAsync();

        var subscription = Subscription.Create(shop.Id, plan, BillingCycle.Monthly, Today, seats);
        var period = subscription.CreatePeriodForPayment(paid, periodCount: 1, Terms.GracePeriodDays, Today);
        db.Subscriptions.Add(subscription);
        db.Payments.Add(
            new Payment
            {
                TenantId = shop.Id,
                Amount = paid,
                PaidAt = Now,
                PaymentMethod = PaymentMethod.Manual,
                Period = period,
            }
        );
        await db.SaveChangesAsync();
        return shop.Id;
    }

    private static void AddUsers(ApplicationDbContext db, int shop, int count, bool deleted = false)
    {
        for (var i = 0; i < count; i++)
        {
            var name = $"u{Guid.NewGuid():N}"[..16];
            db.Users.Add(
                new ApplicationUser
                {
                    UserName = name,
                    NormalizedUserName = name.ToUpperInvariant(),
                    Email = $"{name}@example.com",
                    NormalizedEmail = $"{name}@EXAMPLE.COM".ToUpperInvariant(),
                    TenantId = shop,
                    IsDeleted = deleted,
                }
            );
        }
    }

    private static Task<int> SeatsOfAsync(ApplicationDbContext db, int shop) =>
        db.Subscriptions.AcrossShops().Where(s => s.TenantId == shop).Select(s => s.SeatCount).SingleAsync();

    private static Task<int> PeriodsOfAsync(ApplicationDbContext db, int shop) =>
        db.Subscriptions.AcrossShops().Where(s => s.TenantId == shop).Select(s => s.Periods.Count).SingleAsync();

    private static Task<bool> CancelledAsync(ApplicationDbContext db, int shop) =>
        db
            .Subscriptions.AcrossShops()
            .AsNoTracking()
            .Where(s => s.TenantId == shop)
            .Select(s => s.CancelAtPeriodEnd)
            .SingleAsync();

    private static SubscriptionStatusChangeNotifier Notifier(IPublisher? publisher = null) =>
        new(publisher ?? new Notified(), NullLogger<SubscriptionStatusChangeNotifier>.Instance);

    /// <summary>The shops whose cached status a handler said is stale.</summary>
    private sealed class Notified : IPublisher
    {
        private readonly ConcurrentQueue<int> _shops = new();

        public IEnumerable<int> Shops => _shops;

        public Task Publish(object notification, CancellationToken cancellationToken = default)
        {
            if (notification is SubscriptionStatusChangedEvent changed)
                _shops.Enqueue(changed.TenantId);
            return Task.CompletedTask;
        }

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Publish((object)notification, cancellationToken);
    }
}
