using System.Globalization;
using KuyumSmart.Application.OrderTracking.Orders.AddCall;
using KuyumSmart.Application.OrderTracking.Orders.SetCallBack;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The call window's rules and the day set without a call: a day is a day to come on the tenant's day, "Aynı kalsın" needs
/// something said, and the call and its call-back land together — in the tenant's own order only.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CallBackCommandTests(SqlServerFixture fixture)
{
    // 29.10 tenant time: the day a call-back may name starts here.
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 29);

    private static AddTrackedOrderCallCommandValidator CallValidator() =>
        new(new FakeLocalizer(), new FixedTimeProvider(Now));

    private static SetTrackedOrderCallBackCommandValidator DayValidator() =>
        new(new FakeLocalizer(), new FixedTimeProvider(Now));

    [Fact]
    public void ACallThatSetsADay_NeedsOne_ToComeOnTheTenantsDay()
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

        var past = validator.Validate(new SetTrackedOrderCallBackCommand(1, Today.AddDays(-1), null));
        Assert.Contains(past.Errors, e => e.ErrorMessage == "Validation.OrderTracking.Call.DayPast");

        Assert.True(validator.Validate(new SetTrackedOrderCallBackCommand(1, Today, null)).IsValid);
        Assert.True(validator.Validate(new SetTrackedOrderCallBackCommand(1, Today.AddDays(3), null)).IsValid);
    }

    [Fact]
    public void TheNoteBesideTheDay_IsOptional_AndAsLongAsTheDomainKeepsIt()
    {
        var validator = DayValidator();
        var day = Today.AddDays(1);

        Assert.True(validator.Validate(new SetTrackedOrderCallBackCommand(1, day, "Maaş yatınca arayın")).IsValid);
        Assert.True(
            validator
                .Validate(new SetTrackedOrderCallBackCommand(1, day, new string('a', TrackedOrder.CallBackNoteMaxLength)))
                .IsValid
        );

        var tooLong = validator.Validate(
            new SetTrackedOrderCallBackCommand(1, day, new string('a', TrackedOrder.CallBackNoteMaxLength + 1))
        );
        Assert.Contains(tooLong.Errors, e => e.PropertyName == nameof(SetTrackedOrderCallBackCommand.Note));
    }

    private async Task<(FakeCurrentUser Tenant, int Id)> OrderAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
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
        return (tenant, order.Id);
    }

    private async Task<KuyumSmart.Domain.Common.Result> CallAsync(
        FakeCurrentUser tenant,
        int id,
        string? note,
        CallBackChoice after,
        DateOnly? day = null
    )
    {
        await using var write = fixture.CreateContext(tenant);
        return await new AddTrackedOrderCallCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new AddTrackedOrderCallCommand(id, note, after, day),
            CancellationToken.None
        );
    }

    private async Task<TrackedOrder> ReadAsync(FakeCurrentUser tenant, int id)
    {
        await using var read = fixture.CreateContext(tenant);
        return await read.TrackedOrders.Include(o => o.Calls).Include(o => o.Events).SingleAsync(o => o.Id == id);
    }

    /// <summary>Set, kept, closed: the call is a row of the log each time, and the order keeps its one day.</summary>
    [RequiresDockerFact]
    public async Task ACall_SetsKeepsAndClosesTheCallBack_AsOneSave()
    {
        var (tenant, id) = await OrderAsync();
        var day = Today.AddDays(2);

        Assert.True((await CallAsync(tenant, id, "Açmadı", CallBackChoice.Set, day)).IsSuccess);
        var set = await ReadAsync(tenant, id);
        Assert.Equal(day, set.CallBackOn);
        Assert.Single(set.Calls);

        Assert.True((await CallAsync(tenant, id, "Yine açmadı", CallBackChoice.Keep)).IsSuccess);
        var kept = await ReadAsync(tenant, id);
        Assert.Equal(day, kept.CallBackOn);
        Assert.Equal(2, kept.Calls.Count);

        Assert.True((await CallAsync(tenant, id, "Ulaştım, hallettik", CallBackChoice.Done)).IsSuccess);
        var done = await ReadAsync(tenant, id);
        Assert.Null(done.CallBackOn);
        Assert.Equal(3, done.Calls.Count);
    }

    [RequiresDockerFact]
    public async Task ARefusedCall_LeavesNothingBehind()
    {
        var (tenant, id) = await OrderAsync();

        var refused = await CallAsync(tenant, id, "Arayacağız", CallBackChoice.Set, day: null);

        Assert.Equal(OrderTrackingErrors.CallBackDayMissing, refused.Error);
        var order = await ReadAsync(tenant, id);
        Assert.Empty(order.Calls);
        Assert.Null(order.CallBackOn);
    }

    [RequiresDockerFact]
    public async Task TheDay_IsSetAndMovedInPlace_WithoutACall_InTheTenantsOwnOrderOnly()
    {
        var (tenant, id) = await OrderAsync();
        async Task<KuyumSmart.Domain.Common.Result> SetAsync(FakeCurrentUser by, DateOnly day)
        {
            await using var write = fixture.CreateContext(by);
            return await new SetTrackedOrderCallBackCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderCallBackCommand(id, day, null),
                CancellationToken.None
            );
        }

        Assert.True((await SetAsync(tenant, Today.AddDays(1))).IsSuccess);
        Assert.True((await SetAsync(tenant, Today.AddDays(4))).IsSuccess);
        var order = await ReadAsync(tenant, id);
        Assert.Equal(Today.AddDays(4), order.CallBackOn);
        Assert.Empty(order.Calls);
        Assert.Equal(2, order.Events.Count(e => e.Kind == TrackedOrderEventKind.CallBackSet));

        // Another tenant does not reach it.
        var other = await SetAsync(FakeCurrentUser.ATenant(), Today.AddDays(9));
        Assert.Equal(OrderTrackingErrors.OrderNotFound, other.Error);
        Assert.Equal(Today.AddDays(4), (await ReadAsync(tenant, id)).CallBackOn);
    }

    private async Task<KuyumSmart.Domain.Common.Result> SetWithNoteAsync(
        FakeCurrentUser tenant,
        int id,
        DateOnly day,
        string? note
    )
    {
        await using var write = fixture.CreateContext(tenant);
        return await new SetTrackedOrderCallBackCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new SetTrackedOrderCallBackCommand(id, day, note),
            CancellationToken.None
        );
    }

    /// <summary>The note is written with the day, read back with it, and leaves with it — through the real table.</summary>
    [RequiresDockerFact]
    public async Task TheNote_IsSavedWithTheDay_AndLeavesWithIt()
    {
        var (tenant, id) = await OrderAsync();
        var day = Today.AddDays(2);

        Assert.True((await SetWithNoteAsync(tenant, id, day, "Maaş yatınca arayın")).IsSuccess);
        var set = await ReadAsync(tenant, id);
        Assert.Equal("Maaş yatınca arayın", set.CallBackNote);
        Assert.Equal(
            $"{day:yyyy-MM-dd} Maaş yatınca arayın",
            set.Events.Last(e => e.Kind == TrackedOrderEventKind.CallBackSet).Detail
        );

        // A call that closes the plan takes the note with the day, and the table accepts it.
        Assert.True((await CallAsync(tenant, id, "Konuştuk", CallBackChoice.Done)).IsSuccess);
        var closed = await ReadAsync(tenant, id);
        Assert.Null(closed.CallBackOn);
        Assert.Null(closed.CallBackNote);
    }

    private async Task<Exception?> RefusedAsync(FakeCurrentUser tenant, int id, string set)
    {
        await using var db = fixture.CreateContext(tenant);
        var update = "UPDATE TrackedOrders SET " + set + " WHERE Id = " + id.ToString(CultureInfo.InvariantCulture);
        return await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync(update));
    }

    /// <summary>The domain nulls a blank and the call-back's end takes the note: the table holds the line against a script.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesANoteWithNoDay_AndAnEmptyNote()
    {
        var (tenant, id) = await OrderAsync();

        var noDay = await RefusedAsync(tenant, id, "CallBackNote = N'Maaş yatınca arayın'");
        var empty = await RefusedAsync(tenant, id, "CallBackOn = '2026-11-02', CallBackNote = N''");

        Assert.Contains("CK_TrackedOrders_CallBackNote", noDay?.Message);
        Assert.Contains("CK_TrackedOrders_CallBackNote", empty?.Message);

        Assert.Null(await RefusedAsync(tenant, id, "CallBackOn = '2026-11-02', CallBackNote = N'Maaş yatınca arayın'"));
        // The day cannot be taken away from under its note.
        var orphaned = await RefusedAsync(tenant, id, "CallBackOn = NULL");
        Assert.Contains("CK_TrackedOrders_CallBackNote", orphaned?.Message);
    }
}
