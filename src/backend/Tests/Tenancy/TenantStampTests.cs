using KuyumSmart.Domain.OrderTracking;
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
/// key copied before EF raises any event, so no stamp can come first, and the save throws.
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

    private async Task AssertOnTheNewRecordAsync(FakeCurrentUser tenant, int id)
    {
        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        var record = await read.WhatsAppCustomers.SingleAsync(c => c.Id == order.CustomerId);
        Assert.Equal((tenant.TenantId!.Value, "+905329876543"), (record.TenantId, record.Phone));
        Assert.Equal(tenant.TenantId.Value, order.TenantId);
    }
}
