using KuyumSmart.Application.OrderTracking.Orders.CancelCallBack;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The shop gives up a call-back from the order itself: the day goes and the order leaves "Aranacaklar", the calls
/// already logged stay, and another shop's order is never reached.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CancelTrackedOrderCallBackTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    private async Task<(FakeCurrentUser Shop, int Id)> OrderWithCallBackAsync()
    {
        var shop = FakeCurrentUser.AShop();
        await using var db = fixture.CreateContext(shop);
        var order = TrackedOrder
            .Enter(
                901,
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
        order.RecordCall("Havale yapacak", CallBackChoice.Set, new DateOnly(2026, 10, 31), Now);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return (shop, order.Id);
    }

    private async Task<KuyumSmart.Domain.Common.Result> CancelAsync(FakeCurrentUser shop, int id)
    {
        await using var write = fixture.CreateContext(shop);
        return await new CancelTrackedOrderCallBackCommandHandler(write, new FixedTimeProvider(Now.AddDays(1))).Handle(
            new CancelTrackedOrderCallBackCommand(id),
            CancellationToken.None
        );
    }

    [RequiresDockerFact]
    public async Task TheCallBack_IsTakenOff_AndTheCallStays()
    {
        var (shop, id) = await OrderWithCallBackAsync();

        Assert.True((await CancelAsync(shop, id)).IsSuccess);

        await using var read = fixture.CreateContext(shop);
        var order = await read
            .TrackedOrders.Include(o => o.Calls)
            .Include(o => o.Events)
            .SingleAsync(o => o.Id == id);
        Assert.Null(order.CallBackOn);
        Assert.Equal("Havale yapacak", Assert.Single(order.Calls).Note);
        Assert.Equal(TrackedOrderEventKind.CallBackCancelled, order.Events.OrderBy(e => e.Id).Last().Kind);
    }

    [RequiresDockerFact]
    public async Task AnotherShopsOrder_IsNotFound_AndKeepsItsCallBack()
    {
        var (owner, id) = await OrderWithCallBackAsync();

        var result = await CancelAsync(FakeCurrentUser.AShop(), id);

        Assert.Equal(OrderTrackingErrors.OrderNotFound, result.Error);
        await using var read = fixture.CreateContext(owner);
        Assert.Equal(new DateOnly(2026, 10, 31), (await read.TrackedOrders.SingleAsync(o => o.Id == id)).CallBackOn);
    }

    [RequiresDockerFact]
    public async Task AnOrderThatIsNotThere_IsNotFound()
    {
        var (shop, id) = await OrderWithCallBackAsync();

        Assert.Equal(OrderTrackingErrors.OrderNotFound, (await CancelAsync(shop, id + 1_000_000)).Error);
    }
}
