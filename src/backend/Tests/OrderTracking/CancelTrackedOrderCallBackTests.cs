using KuyumSmart.Application.OrderTracking.Orders.CancelCallBack;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The tenant gives up a call-back from the order itself: the day goes and the order leaves "Aranacaklar", the calls
/// already logged stay, and another tenant's order is never reached.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CancelTrackedOrderCallBackTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    private async Task<(FakeCurrentUser Tenant, int Id)> OrderWithCallBackAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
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
        return (tenant, order.Id);
    }

    private async Task<KuyumSmart.Domain.Common.Result> CancelAsync(FakeCurrentUser tenant, int id)
    {
        await using var write = fixture.CreateContext(tenant);
        return await new CancelTrackedOrderCallBackCommandHandler(write, new FixedTimeProvider(Now.AddDays(1))).Handle(
            new CancelTrackedOrderCallBackCommand(id),
            CancellationToken.None
        );
    }

    [RequiresDockerFact]
    public async Task TheCallBack_IsTakenOff_AndTheCallStays()
    {
        var (tenant, id) = await OrderWithCallBackAsync();

        Assert.True((await CancelAsync(tenant, id)).IsSuccess);

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.Include(o => o.Calls).Include(o => o.Events).SingleAsync(o => o.Id == id);
        Assert.Null(order.CallBackOn);
        Assert.Equal("Havale yapacak", Assert.Single(order.Calls).Note);
        Assert.Equal(TrackedOrderEventKind.CallBackCancelled, order.Events.OrderBy(e => e.Id).Last().Kind);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsOrder_IsNotFound_AndKeepsItsCallBack()
    {
        var (owner, id) = await OrderWithCallBackAsync();

        var result = await CancelAsync(FakeCurrentUser.ATenant(), id);

        Assert.Equal(OrderTrackingErrors.OrderNotFound, result.Error);
        await using var read = fixture.CreateContext(owner);
        Assert.Equal(new DateOnly(2026, 10, 31), (await read.TrackedOrders.SingleAsync(o => o.Id == id)).CallBackOn);
    }

    [RequiresDockerFact]
    public async Task AnOrderThatIsNotThere_IsNotFound()
    {
        var (tenant, id) = await OrderWithCallBackAsync();

        Assert.Equal(OrderTrackingErrors.OrderNotFound, (await CancelAsync(tenant, id + 1_000_000)).Error);
    }
}
