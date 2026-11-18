using KuyumSmart.Application.OrderTracking.Orders.DeleteCall;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A call logged by mistake is taken out by the one who logged it or by the tenant's owner — not by another member of
/// the staff, and never across tenants — and what was written goes with it, the timeline's step included.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DeleteTrackedOrderCallTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    /// <summary>One tenant: its owner and two members of the staff.</summary>
    private static (FakeCurrentUser Owner, FakeCurrentUser Anna, FakeCurrentUser Berk) Team()
    {
        var tenant = Random.Shared.Next(100_000, int.MaxValue);
        return (
            new FakeCurrentUser { TenantId = tenant, UserId = 1 },
            new FakeCurrentUser
            {
                TenantId = tenant,
                UserId = 2,
                Role = KuyumSmart.Domain.Common.Roles.StoreStaff,
            },
            new FakeCurrentUser
            {
                TenantId = tenant,
                UserId = 3,
                Role = KuyumSmart.Domain.Common.Roles.StoreStaff,
            }
        );
    }

    private async Task<int> OrderAsync(FakeCurrentUser by)
    {
        await using var db = fixture.CreateContext(by);
        var order = TrackedOrder
            .Enter(
                903,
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
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    /// <summary>The call is logged by <paramref name="by"/>, which is whom the row's audit stamp names.</summary>
    private async Task<int> LogCallAsync(FakeCurrentUser by, int orderId, string note, int minute)
    {
        // The app's own audit stamp, which the fixture leaves out: who logged the call is what this is about.
        await using var db = fixture.CreateContext(by, new AuditableEntityInterceptor(TimeProvider.System, by));
        var order = await db.TrackedOrders.Include(o => o.Calls).SingleAsync(o => o.Id == orderId);
        Assert.True(order.RecordCall(note, CallBackChoice.Done, null, Now.AddMinutes(minute)).IsSuccess);
        await db.SaveChangesAsync();
        return order.Calls.Single(c => c.Note == note).Id;
    }

    private async Task<KuyumSmart.Domain.Common.Result> DeleteAsync(FakeCurrentUser by, int orderId, int callId)
    {
        await using var write = fixture.CreateContext(by);
        return await new DeleteTrackedOrderCallCommandHandler(write, by, new FixedTimeProvider(Now.AddHours(1))).Handle(
            new DeleteTrackedOrderCallCommand(orderId, callId),
            CancellationToken.None
        );
    }

    private async Task<TrackedOrder> ReadAsync(FakeCurrentUser by, int orderId)
    {
        await using var read = fixture.CreateContext(by);
        return await read.TrackedOrders.Include(o => o.Calls).Include(o => o.Events).SingleAsync(o => o.Id == orderId);
    }

    [RequiresDockerFact]
    public async Task TheOneWhoLoggedACall_TakesItOut_AndItsNoteIsGoneFromTheOrder()
    {
        var (owner, anna, _) = Team();
        var order = await OrderAsync(owner);
        var wrong = await LogCallAsync(anna, order, "Yanlış müşterinin bilgisi", minute: 1);
        await LogCallAsync(anna, order, "Havale geldi", minute: 2);

        Assert.True((await DeleteAsync(anna, order, wrong)).IsSuccess);

        var read = await ReadAsync(anna, order);
        Assert.Equal("Havale geldi", Assert.Single(read.Calls).Note);
        Assert.DoesNotContain(read.Events, e => e.Detail == "Yanlış müşterinin bilgisi");
        Assert.Equal(TrackedOrderEventKind.CallDeleted, read.Events.OrderBy(e => e.Id).Last().Kind);
        Assert.Null(read.Events.OrderBy(e => e.Id).Last().Detail);
    }

    [RequiresDockerFact]
    public async Task AnotherMemberOfTheStaff_IsRefused_AndTheCallStays()
    {
        var (owner, anna, berk) = Team();
        var order = await OrderAsync(owner);
        var call = await LogCallAsync(anna, order, "Havale yapacak", minute: 1);

        var refused = await DeleteAsync(berk, order, call);

        Assert.Equal(OrderTrackingErrors.CallNotYours, refused.Error);
        Assert.Single((await ReadAsync(owner, order)).Calls);
    }

    [RequiresDockerFact]
    public async Task TheOwner_TakesOutAnyCall()
    {
        var (owner, anna, _) = Team();
        var order = await OrderAsync(owner);
        var call = await LogCallAsync(anna, order, "Havale yapacak", minute: 1);

        Assert.True((await DeleteAsync(owner, order, call)).IsSuccess);

        Assert.Empty((await ReadAsync(owner, order)).Calls);
    }

    [RequiresDockerFact]
    public async Task AnotherTenant_FindsNeitherTheOrderNorItsCall()
    {
        var (owner, anna, _) = Team();
        var order = await OrderAsync(owner);
        var call = await LogCallAsync(anna, order, "Havale yapacak", minute: 1);

        var stranger = await DeleteAsync(FakeCurrentUser.ATenant(), order, call);

        Assert.Equal(OrderTrackingErrors.OrderNotFound, stranger.Error);
        Assert.Single((await ReadAsync(owner, order)).Calls);
    }

    [RequiresDockerFact]
    public async Task ACallThatIsNotThere_IsNotFound()
    {
        var (owner, anna, _) = Team();
        var order = await OrderAsync(owner);
        var call = await LogCallAsync(anna, order, "Havale yapacak", minute: 1);

        Assert.Equal(OrderTrackingErrors.CallNotFound, (await DeleteAsync(owner, order, call + 1_000_000)).Error);
    }

    /// <summary>The drawer offers the button to exactly the callers the command would let through.</summary>
    [RequiresDockerFact]
    public async Task TheDrawer_OffersTheDeleteToTheAuthorAndTheOwnerOnly()
    {
        var (owner, anna, berk) = Team();
        var order = await OrderAsync(owner);
        await LogCallAsync(anna, order, "Havale yapacak", minute: 1);

        async Task<bool> OfferedToAsync(FakeCurrentUser by)
        {
            await using var read = fixture.CreateContext(by);
            var detail = await new GetTrackedOrderQueryHandler(read, by, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrderQuery(order),
                CancellationToken.None
            );
            Assert.True(detail.IsSuccess);
            return detail.Value.Calls.Single().CanDelete;
        }

        Assert.True(await OfferedToAsync(anna));
        Assert.True(await OfferedToAsync(owner));
        Assert.False(await OfferedToAsync(berk));
    }
}
