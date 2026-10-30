using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Subscriptions.Create;
using KuyumSmart.Application.Subscriptions.RecordPayment;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// Every table that holds a tenant's rows carries the tenant itself (spec §8.5): a child row is filtered on its own
/// column, not only through its parent, and the database holds it to its parent's tenant by the pair the foreign key is
/// made of.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TenantOwnedTablesTests(SqlServerFixture fixture)
{
    /// <summary>
    /// ASP.NET Identity's rows of an account — its roles, claims, logins and tokens. Reached only by the user's id
    /// through <c>UserManager</c>, and holding no business data (spec §8.5).
    /// </summary>
    private static readonly Type[] IdentityRows =
    [
        typeof(IdentityUserRole<int>),
        typeof(IdentityUserClaim<int>),
        typeof(IdentityUserLogin<int>),
        typeof(IdentityUserToken<int>),
    ];

    private static readonly SubscriptionOptions Terms = new()
    {
        GracePeriodDays = 7,
        SuspensionPeriodDays = 30,
        DefaultTrialDays = 14,
    };

    private static readonly FixedTimeProvider Clock = new(new DateTimeOffset(2026, 10, 30, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// A row whose foreign key to a tenant's row cannot be empty is that tenant's row too, and so is a row held the
    /// same way to it: every such table is a tenant entity, filtered on its own column. A table with a tenant column is
    /// one as well. Only Identity's rows of an account are left to it.
    /// </summary>
    /// <remarks>
    /// "Cannot be empty" is the column, not EF's relationship: a child whose parent carries a filter it does not was
    /// marked optional to keep EF from warning (docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md), and its column is
    /// still NOT NULL. An owned type is read only with its owner, whose filter is therefore its own; its table carries
    /// the tenant in the key to its owner.
    /// </remarks>
    [Fact]
    public void Every_table_holding_tenant_rows_is_a_tenant_entity()
    {
        using var db = ModelOnlyContext.Create();
        var holding = TablesHoldingTenantRows(db.Model);

        AssertNone(
            "reach a tenant's row and are no tenant entity",
            holding.Where(t => !t.IsOwned() && !IsTenants(t) && !IdentityRows.Contains(t.ClrType))
        );
        AssertNone(
            "are owned without the tenant in the key to their owner",
            holding.Where(t =>
                t.IsOwned() && t.FindOwnership()!.Properties.All(p => p.Name != nameof(ITenantEntity.TenantId))
            )
        );
        AssertNone(
            "have a tenant column and are no tenant entity",
            db.Model.GetEntityTypes()
                .Where(t => !t.IsOwned() && t.FindProperty(nameof(ITenantEntity.TenantId)) is not null && !IsTenants(t))
        );
        // Each one excused is still reached: a name left behind by a table that is gone excuses nothing.
        Assert.Equal(
            IdentityRows.Select(t => t.Name).Order(),
            holding.Select(t => t.ClrType).Where(IdentityRows.Contains).Select(t => t.Name).Order()
        );
    }

    /// <summary>
    /// A photo of another tenant's piece is refused by the database: the photo takes its session's tenant, and no piece
    /// is under that tenant with that id.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_child_of_another_tenants_parent_cannot_be_saved()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var other = await TenantSeed.TenantAsync(fixture);
        var theirs = (await TenantSeed.ProductsAsync(fixture, other, 1))[0];
        try
        {
            await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
            db.ProductImages.Add(
                new ProductImage
                {
                    ProductId = theirs,
                    ImageKey = $"tenancy/{Guid.NewGuid():N}.jpg",
                    OriginalFileName = "kolye.jpg",
                }
            );

            var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            Assert.Equal(547, Assert.IsType<SqlException>(refused.InnerException).Number);
        }
        finally
        {
            await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
        }
    }

    /// <summary>
    /// The platform records a payment for a tenant it names, in a scope with no tenant to stamp: the period it opens
    /// takes the tenant of the subscription it belongs to.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_payment_the_platform_records_opens_a_period_of_its_tenant()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await PlanAsync(db);
        var tenant = await TenantAsync(db);
        db.Subscriptions.Add(Subscription.Create(tenant, plan, BillingCycle.Monthly, new DateOnly(2026, 10, 1), 2));
        await db.SaveChangesAsync();

        var paid = await new RecordPaymentCommandHandler(
            db,
            Options.Create(Terms),
            Notifier(),
            Clock,
            NullLogger<RecordPaymentCommandHandler>.Instance
        ).Handle(
            new RecordPaymentCommand(tenant, PeriodCount: 1, IsSupplementary: false, PaymentMethod.Manual, 900m),
            CancellationToken.None
        );

        Assert.True(paid.IsSuccess, paid.IsFailure ? paid.Error.Code : null);
        Assert.Equal([tenant], await PeriodTenantsAsync(db, tenant));
    }

    /// <summary>The platform opens a trial for a tenant it names: the trial's period is that tenant's.</summary>
    [RequiresDockerFact]
    public async Task A_trial_the_platform_opens_is_a_period_of_its_tenant()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await PlanAsync(db);
        var tenant = await TenantAsync(db);

        var opened = await new CreateSubscriptionCommandHandler(db, Options.Create(Terms), Notifier(), Clock).Handle(
            new CreateSubscriptionCommand(
                tenant,
                plan.Id,
                BillingCycle.Monthly,
                SeatCount: 1,
                ProductLimitOverride: null,
                IsTrial: true
            ),
            CancellationToken.None
        );

        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
        Assert.Equal([tenant], await PeriodTenantsAsync(db, tenant));
    }

    /// <summary>
    /// A jeweler signing up has no tenant yet, and no scope names one: the new tenant's trial period takes it from
    /// the subscription the sign-up opens.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_sign_up_opens_a_trial_period_of_the_new_tenant()
    {
        int plan;
        await using (var db = fixture.CreateContext(DataScope.Platform))
            plan = (await PlanAsync(db)).Id;
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.None);
        var services = request.ServiceProvider;
        var context = services.GetRequiredService<IApplicationDbContext>();
        var provisioning = new TenantProvisioningService(
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<IIdentityDirectory>(),
            context,
            new FakeLocalizer(),
            Options.Create(Terms),
            Options.Create(new WelcomeCreditOptions { Enabled = false }),
            Clock
        );

        var signedUp = await provisioning.ProvisionAsync(
            new TenantProvisioning(
                $"Kuyum {Guid.NewGuid():N}"[..20],
                "Vitrin",
                $"{Guid.NewGuid():N}@example.com",
                IdentityHost.Password,
                "Ayşe",
                "Yılmaz",
                DisplayCurrency.TRY,
                BillingCycle.Monthly,
                SeatCount: 1,
                IsTrial: true
            ),
            async ct => Result.Success(await context.SubscriptionPlans.SingleAsync(p => p.Id == plan, ct)),
            CancellationToken.None
        );

        Assert.True(signedUp.IsSuccess, signedUp.IsFailure ? signedUp.Error.Code : null);
        await using var read = fixture.CreateContext(DataScope.Platform);
        Assert.Equal([signedUp.Value.TenantId], await PeriodTenantsAsync(read, signedUp.Value.TenantId));
    }

    /// <summary>
    /// Every table a tenant's row reaches by a foreign key that cannot be empty, and every table reached the same way
    /// from those: the tenant entities, the accounts, and whatever hangs off either.
    /// </summary>
    private static HashSet<IEntityType> TablesHoldingTenantRows(IModel model)
    {
        var holding = model.GetEntityTypes().Where(IsTenants).ToHashSet();
        bool grew;
        do
        {
            grew = false;
            foreach (var type in model.GetEntityTypes().Where(t => !holding.Contains(t)))
                if (
                    type.GetForeignKeys()
                        .Any(fk => holding.Contains(fk.PrincipalEntityType) && fk.Properties.All(p => !p.IsNullable))
                )
                    grew |= holding.Add(type);
        } while (grew);

        return holding;
    }

    private static void AssertNone(string what, IEnumerable<IEntityType> types)
    {
        var tables = types.Select(t => t.GetTableName()).Order().ToList();
        Assert.True(tables.Count == 0, $"{tables.Count} tables {what}: {string.Join(", ", tables)}");
    }

    private static bool IsTenants(IEntityType type) =>
        typeof(ITenantEntity).IsAssignableFrom(type.ClrType)
        || typeof(IMayBelongToTenant).IsAssignableFrom(type.ClrType);

    /// <summary>The tenant each of a tenant's periods is stored under, read from the column itself.</summary>
    private static Task<List<int>> PeriodTenantsAsync(ApplicationDbContext db, int tenant) =>
        db
            .Database.SqlQuery<int>(
                $"""
                SELECT p.TenantId AS Value
                FROM SubscriptionPeriods p
                JOIN Subscriptions s ON s.Id = p.SubscriptionId
                WHERE s.TenantId = {tenant}
                """
            )
            .ToListAsync();

    private static async Task<SubscriptionPlan> PlanAsync(ApplicationDbContext db)
    {
        var plan = SubscriptionPlan.Create($"Plan {Guid.NewGuid():N}", TenantModules.Core, null);
        db.SubscriptionPlans.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }

    private static async Task<int> TenantAsync(ApplicationDbContext db)
    {
        var tenant = new Tenant { Name = $"Kuyum {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private static SubscriptionStatusChangeNotifier Notifier() =>
        new(new NoPublisher(), NullLogger<SubscriptionStatusChangeNotifier>.Instance);

    private sealed class NoPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }
}
