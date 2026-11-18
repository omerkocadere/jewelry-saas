using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// A tenant's new row takes the data scope's tenant when it is added, before EF copies its key into the rows that point
/// at it. A saved row's tenant is part of its key to a parent and cannot change, so a parent stamped only at the save
/// would hand a saved row tenant 0, and the save would throw.
/// </summary>
/// <remarks>
/// The parent is added (<c>Add</c>), as every handler does: one EF finds only through a saved row's navigation has its
/// key copied before EF raises any event, so no stamp can come first, and the save throws. A row given a tenant keeps
/// it, and work whose scope was never set saves nothing.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantStampTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(int number) =>
        TrackedOrder
            .Enter(
                number,
                Now,
                new OrderCustomer("omer", "+905321234567", "Adana", "Aladağ", "123"),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"))],
                1,
                Now
            )
            .Value;

    private async Task<int> SavedOrderAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext(tenant);
        var order = Order(950);
        order.BelongTo(WhatsAppCustomer.Create("omer", "+905321234567"));
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    /// <summary>A saved order moved to a customer record made, and added, in the same save.</summary>
    [RequiresDockerFact]
    public async Task A_saved_row_moved_to_a_parent_added_in_the_same_save_keeps_its_tenant()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SavedOrderAsync(tenant);

        await using (var db = fixture.CreateContext(tenant))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == id);
            var made = WhatsAppCustomer.Create("ayşe", "+905329876543");
            db.WhatsAppCustomers.Add(made);
            order.BelongTo(made);
            await db.SaveChangesAsync();
        }

        await AssertOnTheNewRecordAsync(tenant, id);
    }

    /// <summary>
    /// Work nobody scoped — a job or a service that skipped the pipeline and the runner — writes nothing, a row that
    /// names its own tenant included: it fails as a read in it would.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_save_whose_scope_was_never_set_throws()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .Options;
        await using var db = new ApplicationDbContext(options, new DataScopeHolder());

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            db.Stores.Add(new Store { TenantId = tenant, Name = "Kapsamsız" });
            await db.SaveChangesAsync();
        });

        Assert.StartsWith("No data scope", refused.Message);
    }

    /// <summary>
    /// A saved row moved to a new parent that is never added — EF finds the parent through the row's navigation — throws at
    /// the save: EF copies the parent's key, tenant 0, before any event lets the stamp in, and a saved order's tenant is
    /// part of its key. Nothing is written; the order keeps its tenant and its customer.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_saved_row_moved_to_a_parent_never_added_throws_and_keeps_its_tenant()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SavedOrderAsync(tenant);
        int? customer;
        await using (var db = fixture.CreateContext(tenant))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == id);
            customer = order.CustomerId;
            order.BelongTo(WhatsAppCustomer.Create("ayşe", "+905329876543"));

            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

            Assert.StartsWith("The property 'TrackedOrder.TenantId' is part of a key", refused.Message);
        }

        await using var read = fixture.CreateContext(tenant);
        var saved = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal((tenant.TenantId!.Value, customer), (saved.TenantId, saved.CustomerId));
    }

    /// <summary>
    /// The save itself asks for the scope, whatever it writes: a row that is no tenant's — a plan — is added without the
    /// scope being asked, and in work whose scope was never set the save refuses it, by either door.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_save_of_a_row_no_tenant_owns_still_needs_a_scope(bool saveAsync)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(fixture.ConnectionString)
            .Options;
        await using var db = new ApplicationDbContext(options, new DataScopeHolder());
        db.SubscriptionPlans.Add(SubscriptionPlan.Create($"Plan {Guid.NewGuid():N}", TenantModules.Core, null));

        var refused = saveAsync
            ? await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync())
            : Assert.Throws<InvalidOperationException>(() => db.SaveChanges());

        Assert.StartsWith("No data scope", refused.Message);
    }

    public static TheoryData<string> Scopes => ["tenant", "platform", "none"];

    /// <summary>
    /// A row given its tenant keeps it, whatever scope adds it: the stamp only fills a tenant left empty.
    /// </summary>
    [RequiresDockerTheory]
    [MemberData(nameof(Scopes))]
    public async Task A_row_given_its_tenant_keeps_it_in_every_scope(string kind)
    {
        var mine = await TenantSeed.TenantAsync(fixture);
        var given = await TenantSeed.TenantAsync(fixture);
        var scope = kind switch
        {
            "tenant" => DataScope.Tenant(mine),
            "platform" => DataScope.Platform,
            _ => DataScope.None,
        };
        var store = new Store { TenantId = given, Name = "Verilen" };

        await using (var db = fixture.CreateContext(scope))
        {
            db.Stores.Add(store);
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(DataScope.Platform);
        Assert.Equal(
            given,
            await read.Stores.AcrossTenants().Where(s => s.Id == store.Id).Select(s => s.TenantId).SingleAsync()
        );
    }

    /// <summary>A tracked row switched to added takes the scope's tenant, as one added outright does.</summary>
    [Fact]
    public void A_row_switched_to_added_takes_the_scopes_tenant()
    {
        using var db = ModelOnlyContext.Create(DataScope.Tenant(5));
        var store = new Store { Id = 77, Name = "Bağlanan" };
        db.Attach(store);

        db.Entry(store).State = EntityState.Added;

        Assert.Equal(5, store.TenantId);
    }

    private async Task AssertOnTheNewRecordAsync(FakeCurrentUser tenant, int id)
    {
        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        var record = await read.WhatsAppCustomers.SingleAsync(c => c.Id == order.CustomerId);
        Assert.Equal((tenant.TenantId!.Value, "+905329876543"), (record.TenantId, record.Phone));
        Assert.Equal(tenant.TenantId.Value, order.TenantId);
    }
}
