using KuyumSmart.Application.OrderTracking.Orders.DeleteTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Services.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A WhatsApp order opened by mistake goes for good — once cancelled, and only when nothing was made from it. A web order
/// is the web shop's: the next sync would bring it back.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DeleteTrackedOrderTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 24, 9, 0, 0, TimeSpan.Zero);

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

    /// <summary>An order of a tenant of its own, in the state <paramref name="state"/> puts it in — the tenant's reason at hand to cancel it with.</summary>
    private async Task<(FakeCurrentUser Tenant, int Id, int CustomerId)> SavedAsync(
        Action<TrackedOrder, OrderCancelReason> state
    )
    {
        var tenant = FakeCurrentUser.ATenant();
        var reason = await fixture.CancelReasonAsync(tenant);
        await using var db = fixture.CreateContext(tenant);
        var customer = WhatsAppCustomer.Create("omer", "+905321234567");
        var order = Order(900);
        order.BelongTo(customer);
        state(order, reason);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return (tenant, order.Id, customer.Id);
    }

    private async Task<KuyumSmart.Domain.Common.Result> DeleteAsync(FakeCurrentUser tenant, int id)
    {
        await using var write = fixture.CreateContext(tenant);
        return await new DeleteTrackedOrderCommandHandler(
            write,
            new FixedTimeProvider(Now),
            new SqlDhlWriteLock(write)
        ).Handle(new DeleteTrackedOrderCommand(id), CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task ACancelledWhatsAppOrder_IsDeleted_WithItsPieces_AndTheCustomerStays()
    {
        var (tenant, id, customerId) = await SavedAsync((o, reason) => o.Cancel(Now, reason));

        Assert.True((await DeleteAsync(tenant, id)).IsSuccess);

        await using var read = fixture.CreateContext(tenant);
        Assert.False(await read.TrackedOrders.AnyAsync(o => o.Id == id));
        Assert.Equal(0, await read.Set<TrackedOrderLine>().CountAsync(l => l.TrackedOrderId == id));
        Assert.True(await read.WhatsAppCustomers.AnyAsync(c => c.Id == customerId));
    }

    /// <summary>
    /// A cancelled order may hold a DHL parcel. Deleted with it, the parcel would stay marked tied with no order holding it
    /// and never reach the waiting list: it goes back to waiting for a person.
    /// </summary>
    [RequiresDockerFact]
    public async Task DeletingAnOrderThatHoldsADhlParcel_PutsTheParcelBackToWaiting()
    {
        var tenant = FakeCurrentUser.ATenant();
        var order = DhlParcelTestData.WhatsApp(
            1,
            "Zeynep Arslan",
            "Afyonkarahisar",
            1500m,
            DhlParcelTestData.ShipDay.AddDays(-3)
        );
        Assert.True(order.Cancel(Now, await fixture.CancelReasonAsync(tenant)).IsSuccess);
        var orderId = (await DhlParcelTestData.SeedOrdersAsync(fixture, tenant, order))[0];
        var parcelId = (
            await DhlParcelTestData.SeedParcelsAsync(
                fixture,
                tenant,
                DhlParcelTestData.Waiting("100000000201", DhlParcelTestData.ShipDay)
            )
        )[0];
        await DhlParcelTestData.SeedTieAsync(fixture, tenant, parcelId, orderId);

        var deleted = await DeleteAsync(tenant, orderId);

        Assert.True(deleted.IsSuccess, deleted.IsFailure ? deleted.Error.Code : null);
        await using var read = fixture.CreateContext(tenant);
        Assert.False(await read.TrackedOrders.AnyAsync(o => o.Id == orderId));
        var parcel = await read.DhlParcels.SingleAsync(p => p.Id == parcelId);
        Assert.Equal((DhlWaitReason?)DhlWaitReason.UntiedByHand, parcel.WaitReason);
    }

    /// <summary>A parcel that another order of its box still holds stays tied when one of them goes.</summary>
    [RequiresDockerFact]
    public async Task DeletingOneOfTwoOrdersOfAParcel_LeavesTheParcelTiedToTheOther()
    {
        var tenant = FakeCurrentUser.ATenant();
        var first = DhlParcelTestData.WhatsApp(
            1,
            "Zeynep Arslan",
            "Afyonkarahisar",
            1000m,
            DhlParcelTestData.ShipDay.AddDays(-3)
        );
        Assert.True(first.Cancel(Now, await fixture.CancelReasonAsync(tenant)).IsSuccess);
        var second = DhlParcelTestData.WhatsApp(
            2,
            "Zeynep Arslan",
            "Afyonkarahisar",
            500m,
            DhlParcelTestData.ShipDay.AddDays(-3)
        );
        var orders = await DhlParcelTestData.SeedOrdersAsync(fixture, tenant, first, second);
        var parcelId = (
            await DhlParcelTestData.SeedParcelsAsync(
                fixture,
                tenant,
                DhlParcelTestData.Waiting("100000000202", DhlParcelTestData.ShipDay)
            )
        )[0];
        await DhlParcelTestData.SeedTieAsync(fixture, tenant, parcelId, orders);

        Assert.True((await DeleteAsync(tenant, orders[0])).IsSuccess);

        Assert.Null((await DhlParcelTestData.ParcelAsync(fixture, tenant, parcelId)).WaitReason);
        Assert.Equal((int?)parcelId, (await DhlParcelTestData.OrderAsync(fixture, tenant, orders[1])).DhlParcelId);
    }

    /// <summary>
    /// Deleting an order that holds a DHL parcel waits for the tenant's other DHL write (here, a tie that has taken the
    /// lock and not yet committed), then goes through.
    /// </summary>
    [RequiresDockerFact]
    public async Task DeletingAnOrderThatHoldsADhlParcel_WaitsForTheTenantsDhlLock()
    {
        var tenant = FakeCurrentUser.ATenant();
        var order = DhlParcelTestData.WhatsApp(
            1,
            "Zeynep Arslan",
            "Afyonkarahisar",
            1500m,
            DhlParcelTestData.ShipDay.AddDays(-3)
        );
        Assert.True(order.Cancel(Now, await fixture.CancelReasonAsync(tenant)).IsSuccess);
        var orderId = (await DhlParcelTestData.SeedOrdersAsync(fixture, tenant, order))[0];
        var parcelId = (
            await DhlParcelTestData.SeedParcelsAsync(
                fixture,
                tenant,
                DhlParcelTestData.Waiting("100000000203", DhlParcelTestData.ShipDay)
            )
        )[0];
        await DhlParcelTestData.SeedTieAsync(fixture, tenant, parcelId, orderId);

        await using var holder = fixture.CreateContext(tenant);
        await using var transaction = await holder.Database.BeginTransactionAsync();
        Assert.True(await new SqlDhlWriteLock(holder).TryTakeAsync(CancellationToken.None));

        var delete = DeleteAsync(tenant, orderId);
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        Assert.False(delete.IsCompleted);

        await transaction.CommitAsync();
        Assert.True((await delete).IsSuccess);
        await using var read = fixture.CreateContext(tenant);
        Assert.False(await read.TrackedOrders.AnyAsync(o => o.Id == orderId));
        Assert.Equal(
            (DhlWaitReason?)DhlWaitReason.UntiedByHand,
            (await read.DhlParcels.SingleAsync(p => p.Id == parcelId)).WaitReason
        );
    }

    /// <summary>An order that holds no DHL parcel is deleted through the same turn, and nothing of DHL's is touched.</summary>
    [RequiresDockerFact]
    public async Task DeletingAnOrderWithNoDhlParcel_StillWorks()
    {
        var tenant = FakeCurrentUser.ATenant();
        var order = DhlParcelTestData.WhatsApp(
            1,
            "Zeynep Arslan",
            "Afyonkarahisar",
            1500m,
            DhlParcelTestData.ShipDay.AddDays(-3)
        );
        Assert.True(order.Cancel(Now, await fixture.CancelReasonAsync(tenant)).IsSuccess);
        var orderId = (await DhlParcelTestData.SeedOrdersAsync(fixture, tenant, order))[0];
        var parcelId = (
            await DhlParcelTestData.SeedParcelsAsync(
                fixture,
                tenant,
                DhlParcelTestData.Waiting("100000000204", DhlParcelTestData.ShipDay)
            )
        )[0];

        var deleted = await DeleteAsync(tenant, orderId);

        Assert.True(deleted.IsSuccess, deleted.IsFailure ? deleted.Error.Code : null);
        await using var read = fixture.CreateContext(tenant);
        Assert.False(await read.TrackedOrders.AnyAsync(o => o.Id == orderId));
        Assert.Equal(
            (DhlWaitReason?)DhlWaitReason.NoOrder,
            (await read.DhlParcels.SingleAsync(p => p.Id == parcelId)).WaitReason
        );
    }

    [RequiresDockerFact]
    public async Task AnOpenOrder_IsRefused()
    {
        var (tenant, id, _) = await SavedAsync((_, _) => { });

        Assert.Equal(OrderTrackingErrors.NotCancelled, (await DeleteAsync(tenant, id)).Error);
    }

    [RequiresDockerFact]
    public async Task AnOrderAResendWasMadeFrom_IsRefused()
    {
        var (tenant, id, _) = await SavedAsync((o, _) =>
            o.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)), Now)
        );
        var reason = await fixture.CancelReasonAsync(tenant);
        await using (var db = fixture.CreateContext(tenant))
        {
            var source = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            db.TrackedOrders.Add(TrackedOrder.ResendOf(source, 901, 1, Now).Value);
            source.Cancel(Now, reason);
            await db.SaveChangesAsync();
        }

        Assert.Equal(OrderTrackingErrors.HasCopies, (await DeleteAsync(tenant, id)).Error);
    }

    [RequiresDockerFact]
    public async Task AnUnknownOrder_IsNotFound()
    {
        var tenant = FakeCurrentUser.ATenant();

        Assert.Equal(OrderTrackingErrors.OrderNotFound, (await DeleteAsync(tenant, 123456789)).Error);
    }

    /// <summary>The drawer offers "Siparişi sil" as the server answers it — cancelled, typed, nothing made from it.</summary>
    [RequiresDockerFact]
    public async Task TheDrawer_OffersDelete_OnlyForACancelledOrder()
    {
        var (tenant, open, _) = await SavedAsync((_, _) => { });
        var (other, cancelled, _) = await SavedAsync((o, reason) => o.Cancel(Now, reason));

        async Task<bool> OfferedAsync(FakeCurrentUser user, int id)
        {
            await using var read = fixture.CreateContext(user);
            var detail = await new GetTrackedOrderQueryHandler(read, user, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrderQuery(id),
                CancellationToken.None
            );
            return detail.Value.CanDelete;
        }

        Assert.False(await OfferedAsync(tenant, open));
        Assert.True(await OfferedAsync(other, cancelled));
    }
}
