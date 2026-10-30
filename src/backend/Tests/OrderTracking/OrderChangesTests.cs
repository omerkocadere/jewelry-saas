using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "An order on the panel changed", said to the tenant's open pages by the save itself (<see cref="OrderChangeInterceptor"/>):
/// whatever command or job changed an order or one of its pieces, calls or history steps — and only when something did.
/// A new order is not a change: it rings as an arrival.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderChangesTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 9, 0, 0, TimeSpan.Zero);

    internal sealed class Bus : IOrderChangeBus
    {
        public List<(int TenantId, OrdersChanged Change)> Published { get; } = [];

        public ChannelReader<OrdersChanged> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrdersChanged> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrdersChanged change) => Published.Add((tenantId, change));
    }

    private static TrackedOrder Typed(int number) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddDays(-1),
                new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [new OrderLineDraft(null, null, "Kazımalı Kolye", null, 1, 1000m, new LineAttributes("A"))],
                1,
                Now.AddDays(-1)
            )
            .Value;

    private async Task<int> SeededAsync(FakeCurrentUser tenant)
    {
        await using var db = fixture.CreateContext(tenant);
        var order = Typed(1);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    [RequiresDockerFact]
    public async Task AChangedOrder_IsSaidToItsTenant()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            order.DismissDuplicate(true, Now);
            await db.SaveChangesAsync();
        }

        var published = Assert.Single(bus.Published);
        Assert.Equal(tenant.TenantId, published.TenantId);
        Assert.Equal([id], published.Change.OrderIds);
    }

    // A piece moved to a stage changes the piece's row and a history step, not the order's own row.
    [RequiresDockerFact]
    public async Task APieceMovedToAStage_SaysItsOrderChanged()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        int stageId;
        await using (var seed = fixture.CreateContext(tenant))
        {
            var stage = ProductionStage.Create("Döküm", 1, isReadyToShip: false, isActive: true);
            seed.ProductionStages.Add(stage);
            await seed.SaveChangesAsync();
            stageId = stage.Id;
        }
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            Assert.True(order.SetLineStage(order.Lines.Single().Id, stageId, "Döküm", Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        Assert.Equal([id], Assert.Single(bus.Published).Change.OrderIds);
    }

    // The owner filed a variant type anew and the sync read the same version again: only the piece's choices change —
    // no row of the piece's own, no history step — and the open pages still hear of it.
    [RequiresDockerFact]
    public async Task APiecesChoicesAlone_SayItsOrderChanged()
    {
        var tenant = FakeCurrentUser.ATenant();
        int id;
        await using (var seed = fixture.CreateContext(tenant))
        {
            var order = TrackedOrder.Import(1, Web(lengthFiledAs: LineField.Ignored), Now);
            seed.TrackedOrders.Add(order);
            await seed.SaveChangesAsync();
            id = order.Id;
        }
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            Assert.True(order.ApplyChannel(Web(lengthFiledAs: LineField.Size), Now));
            Assert.Equal(EntityState.Unchanged, db.Entry(order.Lines.Single()).State);
            await db.SaveChangesAsync();
        }

        Assert.Equal([id], Assert.Single(bus.Published).Change.OrderIds);
    }

    private static ChannelOrder Web(LineField lengthFiledAs) =>
        new(
            "ikas-1",
            "4410",
            Now.AddDays(-1),
            new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
            [
                new OrderLineDraft(
                    null,
                    "p-1",
                    "Aile Kolyesi",
                    null,
                    1,
                    1000m,
                    new LineAttributes("A", [new(lengthFiledAs, "Zincir Uzunluğu", "60 cm")]),
                    ExternalLineId: "l-1"
                ),
            ],
            0m,
            1000m,
            OrderPaymentMethod.CreditCard,
            null,
            null,
            1,
            TrackedOrderStatus.Open,
            new OrderShipment(null, null, null, null, null),
            null,
            Now.AddDays(-1)
        );

    // A new order rings as an arrival; said again as a change, every open page would ask for the list twice.
    [RequiresDockerFact]
    public async Task ANewOrder_IsNoChange()
    {
        var tenant = FakeCurrentUser.ATenant();
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            db.TrackedOrders.Add(Typed(1));
            await db.SaveChangesAsync();
        }

        Assert.Empty(bus.Published);
    }

    [RequiresDockerFact]
    public async Task ASaveThatChangesNothing_SaysNothing()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SeededAsync(tenant);
        var bus = new Bus();

        await using (var db = fixture.CreateContext(tenant, new OrderChangeInterceptor(bus)))
        {
            var order = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == id);
            order.DismissDuplicate(false, Now);
            await db.SaveChangesAsync();
        }

        Assert.Empty(bus.Published);
    }
}
