using KuyumSmart.Application.OrderTracking.Orders.AddCall;
using KuyumSmart.Application.OrderTracking.Orders.SetCallBack;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The call window's rules and the day set without a call: a day is a day to come on the shop's day, "Aynı kalsın" needs
/// something said, and the call and its call-back land together — in the shop's own order only.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CallBackCommandTests(SqlServerFixture fixture)
{
    // 29.10 in the shop: the day a call-back may name starts here.
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 29);

    private static AddTrackedOrderCallCommandValidator CallValidator() =>
        new(new FakeLocalizer(), new FixedTimeProvider(Now));

    private static SetTrackedOrderCallBackCommandValidator DayValidator() =>
        new(new FakeLocalizer(), new FixedTimeProvider(Now));

    [Fact]
    public void ACallThatSetsADay_NeedsOne_ToComeOnTheShopsDay()
    {
        var validator = CallValidator();

        var missing = validator.Validate(new AddTrackedOrderCallCommand(1, "Arayacağız", CallBackChoice.Set, null));
        Assert.Contains(missing.Errors, e => e.ErrorMessage == "Validation.OrderTracking.Call.DayMissing");

        var past = validator.Validate(new AddTrackedOrderCallCommand(1, null, CallBackChoice.Set, Today.AddDays(-1)));
        Assert.Contains(past.Errors, e => e.ErrorMessage == "Validation.OrderTracking.Call.DayPast");

        Assert.True(validator.Validate(new AddTrackedOrderCallCommand(1, null, CallBackChoice.Set, Today)).IsValid);
    }

    [Fact]
    public void ACallThatKeepsTheDay_NeedsSomethingSaid_AndOneThatClosesItNeedsNothing()
    {
        var validator = CallValidator();

        var silent = validator.Validate(new AddTrackedOrderCallCommand(1, "  ", CallBackChoice.Keep, null));
        Assert.Contains(silent.Errors, e => e.ErrorMessage == "Validation.OrderTracking.Call.Empty");

        Assert.True(validator.Validate(new AddTrackedOrderCallCommand(1, "Açmadı", CallBackChoice.Keep, null)).IsValid);
        Assert.True(validator.Validate(new AddTrackedOrderCallCommand(1, null, CallBackChoice.Done, null)).IsValid);
    }

    [Fact]
    public void ADaySetOnItsOwn_IsNotInThePast()
    {
        var validator = DayValidator();

        var past = validator.Validate(new SetTrackedOrderCallBackCommand(1, Today.AddDays(-1)));
        Assert.Contains(past.Errors, e => e.ErrorMessage == "Validation.OrderTracking.Call.DayPast");

        Assert.True(validator.Validate(new SetTrackedOrderCallBackCommand(1, Today)).IsValid);
        Assert.True(validator.Validate(new SetTrackedOrderCallBackCommand(1, Today.AddDays(3))).IsValid);
    }

    private async Task<(FakeCurrentUser Shop, int Id)> OrderAsync()
    {
        var shop = FakeCurrentUser.AShop();
        await using var db = fixture.CreateContext(shop);
        var order = TrackedOrder
            .Enter(
                902,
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
        return (shop, order.Id);
    }

    private async Task<KuyumSmart.Domain.Common.Result> CallAsync(
        FakeCurrentUser shop,
        int id,
        string? note,
        CallBackChoice after,
        DateOnly? day = null
    )
    {
        await using var write = fixture.CreateContext(shop);
        return await new AddTrackedOrderCallCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new AddTrackedOrderCallCommand(id, note, after, day),
            CancellationToken.None
        );
    }

    private async Task<TrackedOrder> ReadAsync(FakeCurrentUser shop, int id)
    {
        await using var read = fixture.CreateContext(shop);
        return await read.TrackedOrders.Include(o => o.Calls).Include(o => o.Events).SingleAsync(o => o.Id == id);
    }

    /// <summary>Set, kept, closed: the call is a row of the log each time, and the order keeps its one day.</summary>
    [RequiresDockerFact]
    public async Task ACall_SetsKeepsAndClosesTheCallBack_AsOneSave()
    {
        var (shop, id) = await OrderAsync();
        var day = Today.AddDays(2);

        Assert.True((await CallAsync(shop, id, "Açmadı", CallBackChoice.Set, day)).IsSuccess);
        var set = await ReadAsync(shop, id);
        Assert.Equal(day, set.CallBackOn);
        Assert.Single(set.Calls);

        Assert.True((await CallAsync(shop, id, "Yine açmadı", CallBackChoice.Keep)).IsSuccess);
        var kept = await ReadAsync(shop, id);
        Assert.Equal(day, kept.CallBackOn);
        Assert.Equal(2, kept.Calls.Count);

        Assert.True((await CallAsync(shop, id, "Ulaştım, hallettik", CallBackChoice.Done)).IsSuccess);
        var done = await ReadAsync(shop, id);
        Assert.Null(done.CallBackOn);
        Assert.Equal(3, done.Calls.Count);
    }

    [RequiresDockerFact]
    public async Task ARefusedCall_LeavesNothingBehind()
    {
        var (shop, id) = await OrderAsync();

        var refused = await CallAsync(shop, id, "Arayacağız", CallBackChoice.Set, day: null);

        Assert.Equal(OrderTrackingErrors.CallBackDayMissing, refused.Error);
        var order = await ReadAsync(shop, id);
        Assert.Empty(order.Calls);
        Assert.Null(order.CallBackOn);
    }

    [RequiresDockerFact]
    public async Task TheDay_IsSetAndMovedInPlace_WithoutACall_InTheShopsOwnOrderOnly()
    {
        var (shop, id) = await OrderAsync();
        async Task<KuyumSmart.Domain.Common.Result> SetAsync(FakeCurrentUser by, DateOnly day)
        {
            await using var write = fixture.CreateContext(by);
            return await new SetTrackedOrderCallBackCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderCallBackCommand(id, day),
                CancellationToken.None
            );
        }

        Assert.True((await SetAsync(shop, Today.AddDays(1))).IsSuccess);
        Assert.True((await SetAsync(shop, Today.AddDays(4))).IsSuccess);
        var order = await ReadAsync(shop, id);
        Assert.Equal(Today.AddDays(4), order.CallBackOn);
        Assert.Empty(order.Calls);
        Assert.Equal(2, order.Events.Count(e => e.Kind == TrackedOrderEventKind.CallBackSet));

        // Another shop does not reach it.
        var other = await SetAsync(FakeCurrentUser.AShop(), Today.AddDays(9));
        Assert.Equal(OrderTrackingErrors.OrderNotFound, other.Error);
        Assert.Equal(Today.AddDays(4), (await ReadAsync(shop, id)).CallBackOn);
    }
}
