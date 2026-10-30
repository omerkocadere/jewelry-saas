using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Services;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Subscriptions.RecordPayment;
using KuyumSmart.Application.Tenants.GetAll;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static KuyumSmart.Tests.Subscriptions.SubscriptionTestFactory;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// What a tenant's period costs, through the handler the platform's "Ödeme Kaydet" calls. Every tenant is on a price
/// of its own, so the period is opened at the amount the admin says and that amount is what is recorded — a plan
/// carries no price, and nothing computes one. A tenant that pays nothing is a period at 0, recorded as
/// a payment of 0: that one row is what the tenant's standing, where its next months start, the platform's list of
/// active tenants and the guard against a button pressed twice all read, so such a tenant is special nowhere.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class PeriodAmountTests(SqlServerFixture fixture)
{
    private static readonly SubscriptionOptions Terms = new()
    {
        GracePeriodDays = GraceDays,
        SuspensionPeriodDays = SuspensionDays,
        DefaultTrialDays = 30,
    };

    private static ManualTimeProvider NineInTheMorning() =>
        new(new DateTimeOffset(2026, 10, 9, 9, 0, 0, TimeSpan.Zero));

    [RequiresDockerFact]
    public async Task ATenantIsChargedWhatWasAgreedWithIt()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await ATenant(db);

        var opened = await Handler(db, NineInTheMorning())
            .Handle(TwelveMonths(tenant, amount: 3_000m), CancellationToken.None);

        Assert.True(opened.IsSuccess);
        var period = await db
            .SubscriptionPeriods.AcrossTenants()
            .Include(p => p.Payments)
            .SingleAsync(p => p.Subscription!.TenantId == tenant.Id);
        Assert.Equal(3_000m, period.Amount);
        Assert.Equal(new DateOnly(2027, 10, 8), period.PeriodEnd);
        var payment = Assert.Single(period.Payments);
        Assert.Equal(opened.Value, payment.Id);
        Assert.Equal(3_000m, payment.Amount);
    }

    [RequiresDockerFact]
    public async Task ATenantThatPaysNothing_IsGivenItsMonthsAtZero_AndIsActiveForThem()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await ATenant(db);

        var opened = await Handler(db, NineInTheMorning())
            .Handle(TwelveMonths(tenant, amount: 0m), CancellationToken.None);

        Assert.True(opened.IsSuccess);
        db.ChangeTracker.Clear();
        var subscription = await db
            .Subscriptions.AcrossTenants()
            .ForTenant(tenant.Id, PeriodIncludeStrategy.All)
            .SingleAsync();
        var period = Assert.Single(subscription.Periods);
        Assert.Equal(0m, period.Amount);
        Assert.Equal(new DateOnly(2026, 10, 9), period.PeriodStart);
        Assert.Equal(new DateOnly(2027, 10, 8), period.PeriodEnd);
        Assert.Equal(0m, Assert.Single(period.Payments).Amount);

        var midway = subscription.GetStatusSnapshot(SuspensionDays, new DateOnly(2027, 4, 1));
        Assert.Equal(SubscriptionStatus.Active, midway.Status);
        Assert.Equal(AccessLevel.Full, midway.AccessLevel);

        // Renewed in its last week, the next twelve months start the day after these end — no day given twice.
        var next = subscription.GetNextPeriodStart(new DateOnly(2027, 10, 5));
        Assert.Equal(new DateOnly(2027, 10, 9), next.Date);
        Assert.False(next.IsFreshStart);
    }

    /// <summary>An amount left out is not a period given free: nothing is opened until it is said.</summary>
    [RequiresDockerFact]
    public async Task APeriodWithNoAmountSaid_IsNotOpened()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await ATenant(db);

        var refused = await Handler(db, NineInTheMorning())
            .Handle(TwelveMonths(tenant, amount: null), CancellationToken.None);

        Assert.Equal("Subscription.Payment.AmountRequired", refused.Error.Code);
        Assert.False(await db.SubscriptionPeriods.AcrossTenants().AnyAsync(p => p.Subscription!.TenantId == tenant.Id));
    }

    /// <summary>
    /// One payment opens three years at most, in months or in years. The validator's 36 knows no cycle, so on
    /// a yearly plan the handler is what stops 36 periods from opening 36 years.
    /// </summary>
    [RequiresDockerFact]
    public async Task AYearlyTenant_PaysForThreeYearsAtMost()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await ATenant(db, BillingCycle.Yearly);
        var handler = Handler(db, NineInTheMorning());

        var refused = await handler.Handle(
            new RecordPaymentCommand(tenant.Id, PeriodCount: 4, IsSupplementary: false, PaymentMethod.Manual, 3_000m),
            CancellationToken.None
        );

        Assert.Equal("Subscription.Payment.PeriodCountTooLarge", refused.Error.Code);
        Assert.False(await db.SubscriptionPeriods.AcrossTenants().AnyAsync(p => p.Subscription!.TenantId == tenant.Id));

        var opened = await handler.Handle(
            new RecordPaymentCommand(tenant.Id, PeriodCount: 3, IsSupplementary: false, PaymentMethod.Manual, 3_000m),
            CancellationToken.None
        );

        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
        var period = await db
            .SubscriptionPeriods.AcrossTenants()
            .SingleAsync(p => p.Subscription!.TenantId == tenant.Id);
        Assert.Equal(new DateOnly(2029, 10, 8), period.PeriodEnd);
    }

    /// <summary>
    /// A second press of the button is not a second year. The guard looks for the payment just recorded, and a
    /// payment of nothing is one it must still find.
    /// </summary>
    [RequiresDockerFact]
    public async Task AFreePeriodOpenedTwiceInARow_IsOpenedOnce()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await ATenant(db);
        var clock = NineInTheMorning();
        var handler = Handler(db, clock);

        var first = await handler.Handle(TwelveMonths(tenant, amount: 0m), CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(5));
        var second = await handler.Handle(TwelveMonths(tenant, amount: 0m), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.Equal("Subscription.Payment.Duplicate", second.Error.Code);
        Assert.Equal(
            1,
            await db.SubscriptionPeriods.AcrossTenants().CountAsync(p => p.Subscription!.TenantId == tenant.Id)
        );
    }

    /// <summary>The same months asked for again once the moment has passed are a second, meant extension.</summary>
    [RequiresDockerFact]
    public async Task AFreePeriodOpenedAgainLater_FollowsOnFromTheFirst()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await ATenant(db);
        var clock = NineInTheMorning();
        var handler = Handler(db, clock);

        await handler.Handle(TwelveMonths(tenant, amount: 0m), CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(10));
        var second = await handler.Handle(TwelveMonths(tenant, amount: 0m), CancellationToken.None);

        Assert.True(second.IsSuccess);
        var starts = await db
            .SubscriptionPeriods.AcrossTenants()
            .Where(p => p.Subscription!.TenantId == tenant.Id)
            .OrderBy(p => p.PeriodStart)
            .Select(p => p.PeriodStart)
            .ToListAsync();
        Assert.Equal([new DateOnly(2026, 10, 9), new DateOnly(2027, 10, 9)], starts);
    }

    /// <summary>
    /// The platform's tenant list filters by standing in SQL, on its own copy of the rule. A tenant that pays nothing
    /// is found there by its payment of 0, and takes the road every tenant takes once its months are over.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATenantInsideItsFreeMonths_IsListedAmongTheActive_AndLapsesLikeAnyOther()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await ATenant(db);
        var clock = NineInTheMorning();
        await Handler(db, clock).Handle(TwelveMonths(tenant, amount: 0m), CancellationToken.None);
        db.ChangeTracker.Clear();

        Task<bool> IsListedAs(SubscriptionStatus status) => IsListed(db, clock, tenant, status);

        Assert.True(await IsListedAs(SubscriptionStatus.Active));
        Assert.False(await IsListedAs(SubscriptionStatus.Inactive));

        clock.Advance(TimeSpan.FromDays(367));
        Assert.True(await IsListedAs(SubscriptionStatus.Overdue));
        clock.Advance(TimeSpan.FromDays(GraceDays));
        Assert.True(await IsListedAs(SubscriptionStatus.Suspended));
        clock.Advance(TimeSpan.FromDays(SuspensionDays));
        Assert.True(await IsListedAs(SubscriptionStatus.Inactive));
    }

    /// <summary>Whether the platform's list, filtered to a standing and searched by the tenant's own name, holds the tenant.</summary>
    private static async Task<bool> IsListed(
        ApplicationDbContext db,
        TimeProvider clock,
        Tenant tenant,
        SubscriptionStatus status
    )
    {
        var handler = new GetAllTenantsQueryHandler(db, new NobodyCounted(), clock, Options.Create(Terms));
        var page = await handler.Handle(
            new GetAllTenantsQuery { SubscriptionStatus = status, SearchTerm = tenant.Name },
            CancellationToken.None
        );

        return page.Value.Items.Any(t => t.Id == tenant.Id);
    }

    private static RecordPaymentCommand TwelveMonths(Tenant tenant, decimal? amount) =>
        new(tenant.Id, PeriodCount: 12, IsSupplementary: false, PaymentMethod.Manual, amount);

    /// <summary>A tenant of two people, on a plan of its own.</summary>
    private static async Task<Tenant> ATenant(ApplicationDbContext db, BillingCycle cycle = BillingCycle.Monthly)
    {
        var plan = SubscriptionPlan.Create($"Plan {Guid.NewGuid():N}", TenantModules.Marketplace, null);
        // A name of its own: the container is shared, and the tenant list is searched by it.
        var tenant = new Tenant { Name = $"Online Kuyum {Guid.NewGuid():N}" };
        db.AddRange(plan, tenant);
        await db.SaveChangesAsync();
        db.Subscriptions.Add(Subscription.Create(tenant.Id, plan, cycle, new DateOnly(2026, 10, 9), seatCount: 2));
        await db.SaveChangesAsync();
        return tenant;
    }

    private sealed class NoPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    /// <summary>The tenant list also counts each tenant's people; nothing here turns on the count.</summary>
    private sealed class NobodyCounted : IUserStatisticsService
    {
        public Task<int> CountUsersByTenantAsync(int tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<Dictionary<int, int>> GetUserCountsByTenantsAsync(
            IEnumerable<int> tenantIds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(new Dictionary<int, int>());

        public Task<int> CountAllUsersAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task<int> CountUsersCreatedAfterAsync(
            DateTimeOffset date,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(0);

        public Task<Dictionary<(int Year, int Month), int>> GetMonthlyUserRegistrationsAsync(
            DateTimeOffset since,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(new Dictionary<(int Year, int Month), int>());
    }

    private static RecordPaymentCommandHandler Handler(IApplicationDbContext db, TimeProvider clock) =>
        new(
            db,
            Options.Create(Terms),
            new SubscriptionStatusChangeNotifier(
                new NoPublisher(),
                NullLogger<SubscriptionStatusChangeNotifier>.Instance
            ),
            clock,
            NullLogger<RecordPaymentCommandHandler>.Instance
        );
}
