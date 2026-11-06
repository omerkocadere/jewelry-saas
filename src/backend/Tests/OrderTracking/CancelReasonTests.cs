using System.Globalization;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Reports;
using KuyumSmart.Application.OrderTracking.Reports.GetOrderTrackingReport;
using KuyumSmart.Application.OrderTracking.Setup.DeleteCancelReason;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Application.OrderTracking.Setup.SaveCancelReason;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A cancelled order always says why — one entry of the tenant's own list, held by its id, so the order list filters by it
/// and the report counts it exactly, and a rename of the entry follows every order — and the same rule holds at every
/// layer: the dialog, the domain and the table. The system's own two reasons (ikas cancelled it; cancelled before a reason
/// was asked for) are no entry of the list and nobody picks them. A free-text note sits beside the reason, never in place
/// of it.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CancelReasonTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The first of the reasons a new tenant starts with.</summary>
    private static readonly string Reason = OrderCancelReason.Defaults[0];

    private static readonly string OtherReason = OrderCancelReason.Defaults[1];

    private const string Note = "Telefonda söyledi, kargo bekliyordu";

    /// <summary>Two entries as a database would have numbered them, for the tests that have none.</summary>
    private static readonly OrderCancelReason Picked = TestChoices.Reason(Reason, 11);

    private static readonly OrderCancelReason Another = TestChoices.Reason(OtherReason, 12);

    private static ChannelOrder Channel(int number, TrackedOrderStatus status, DateTimeOffset? changedAt = null) =>
        new(
            "ikas-" + number.ToString(CultureInfo.InvariantCulture),
            number.ToString(CultureInfo.InvariantCulture),
            Now.AddDays(-2),
            new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
            [
                new OrderLineDraft(
                    null,
                    "p-1",
                    "Harf Kolye",
                    null,
                    1,
                    1000m,
                    new LineAttributes("A"),
                    ExternalLineId: "l-" + number.ToString(CultureInfo.InvariantCulture)
                ),
            ],
            0m,
            1000m,
            OrderPaymentMethod.CashOnDelivery,
            null,
            null,
            1,
            status,
            new OrderShipment(null, status is TrackedOrderStatus.Open ? null : "1", null, null, null),
            null,
            changedAt
        );

    private static TrackedOrder Web(int number = 1, TrackedOrderStatus ikas = TrackedOrderStatus.Open) =>
        TrackedOrder.Import(number, Channel(number, ikas), Now);

    private static TrackedOrder Typed(int number = 1) =>
        TrackedOrder
            .Enter(
                number,
                Now,
                new OrderCustomer("omer", "+905321234567", "Adana", "Aladağ", "Kapı"),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"))],
                1,
                Now
            )
            .Value;

    // ─── The domain ──────────────────────────────────────────────────────────

    [Fact]
    public void ACancel_HoldsTheReasonById_KeepsTheNoteTrimmed_AndRepeatsTheReasonsWordsOnItsStep()
    {
        var order = Typed();

        Assert.True(order.Cancel(Now, Picked, $" {Note}  ").IsSuccess);

        Assert.Equal((int?)Picked.Id, order.CancelReasonId);
        Assert.Null(order.CancelSystemReason);
        Assert.Equal(Note, order.CancelNote);
        Assert.Equal((TrackedOrderEventKind.Cancelled, Reason), (order.Events.Last().Kind, order.Events.Last().Detail));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TheNote_IsOptional(string? note)
    {
        var order = Typed();

        Assert.True(order.Cancel(Now, Picked, note).IsSuccess);

        Assert.Null(order.CancelNote);
        Assert.Equal((int?)Picked.Id, order.CancelReasonId);
    }

    [Fact]
    public void ANote_IsCutToItsColumn()
    {
        var order = Typed();

        order.Cancel(Now, Picked, new string('b', TrackedOrder.CancelNoteMaxLength + 50));

        Assert.Equal(TrackedOrder.CancelNoteMaxLength, order.CancelNote!.Length);
    }

    [Fact]
    public void AnOrderThatIsCancelledAlready_KeepsItsFirstReasonAndNote()
    {
        var order = Typed();
        order.Cancel(Now, Picked, Note);

        Assert.Equal(OrderTrackingErrors.Cancelled, order.Cancel(Now.AddHours(1), Another, "Başka not").Error);

        Assert.Equal((int?)Picked.Id, order.CancelReasonId);
        Assert.Equal(Note, order.CancelNote);
    }

    [Fact]
    public void ReopeningAnOrder_TakesReasonAndNoteOff_ButTheStepKeepsTheReasonsWords()
    {
        var order = Typed();
        order.Cancel(Now, Picked, Note);

        Assert.True(order.Reopen(Now.AddHours(1)).IsSuccess);

        Assert.Null(order.CancelReasonId);
        Assert.Null(order.CancelSystemReason);
        Assert.Null(order.CancelNote);
        Assert.Contains(order.Events, e => e.Kind == TrackedOrderEventKind.Cancelled && e.Detail == Reason);
    }

    [Fact]
    public void AnOrderNobodyCancelled_HasNeitherReasonNorNote()
    {
        var web = Web();
        var typed = Typed();
        var later = Now.AddDays(1);
        web.ApplyChannel(Channel(1, TrackedOrderStatus.Shipped, changedAt: later), later);

        foreach (var order in new[] { web, typed })
        {
            Assert.Null(order.CancelReasonId);
            Assert.Null(order.CancelSystemReason);
            Assert.Null(order.CancelNote);
        }
    }

    /// <summary>ikas's own cancel is nobody's to pick a reason for: the order says ikas did, rather than hold a blank.</summary>
    [Fact]
    public void AnOrderIkasCancels_SaysIkasDid_FirstSeenCancelledOrCancelledLater()
    {
        var first = Web(1, TrackedOrderStatus.Cancelled);

        var later = Web(2);
        var when = Now.AddDays(1);
        later.ApplyChannel(Channel(2, TrackedOrderStatus.Cancelled, changedAt: when), when);

        var marked = Web(3);
        marked.SetMarkedUpdated(true, Now);
        marked.ApplyChannel(Channel(3, TrackedOrderStatus.Cancelled, changedAt: when), when);

        foreach (var order in new[] { first, later, marked })
        {
            Assert.Equal(TrackedOrderStatus.Cancelled, order.Status);
            Assert.Equal(SystemCancelReason.ChannelCancelled, order.CancelSystemReason);
            Assert.Null(order.CancelReasonId);
            Assert.Null(order.CancelNote);
        }
    }

    /// <summary>The sync reads the whole order again, and the tenant's reason and note are not its to overwrite.</summary>
    [Fact]
    public void TheSync_LeavesTheTenantsReasonAndNoteAlone()
    {
        var unmarked = Web(1);
        unmarked.Cancel(Now, Picked, Note);
        var marked = Web(2);
        marked.SetMarkedUpdated(true, Now);
        marked.Cancel(Now, Picked, Note);

        var later = Now.AddDays(1);
        unmarked.ApplyChannel(Channel(1, TrackedOrderStatus.Open, changedAt: later), later);
        marked.ApplyChannel(Channel(2, TrackedOrderStatus.Cancelled, changedAt: later), later);
        // ikas cancelling it afterwards changes only its own status: the tenant's reason stands.
        unmarked.ApplyChannel(
            Channel(1, TrackedOrderStatus.Cancelled, changedAt: later.AddHours(1)),
            later.AddHours(1)
        );

        foreach (var order in new[] { unmarked, marked })
        {
            Assert.Equal((int?)Picked.Id, order.CancelReasonId);
            Assert.Null(order.CancelSystemReason);
            Assert.Equal(Note, order.CancelNote);
        }
    }

    [Fact]
    public void AReopenedWebOrder_IkasCancelsLater_SaysIkasDid_WithNoNote()
    {
        var order = Web();
        order.Cancel(Now, Picked, Note);
        Assert.True(order.Reopen(Now.AddHours(1)).IsSuccess);

        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(1, TrackedOrderStatus.Cancelled, changedAt: later), later);

        Assert.Equal(SystemCancelReason.ChannelCancelled, order.CancelSystemReason);
        Assert.Null(order.CancelReasonId);
        Assert.Null(order.CancelNote);
    }

    /// <summary>The words of a system reason are the order list's and the report's own, and each reads back to its kind.</summary>
    [Fact]
    public void TheSystemsReasons_HaveTheirOwnWords_AndEachWordsNamesItsKind()
    {
        Assert.Equal(TrackedOrder.ChannelCancelReason, TrackedOrder.NameOf(SystemCancelReason.ChannelCancelled));
        Assert.Equal(TrackedOrder.UnrecordedCancelReason, TrackedOrder.NameOf(SystemCancelReason.Unrecorded));
        Assert.Equal(SystemCancelReason.ChannelCancelled, TrackedOrder.SystemReasonNamed(TrackedOrder.ChannelCancelReason));
        Assert.Equal(SystemCancelReason.Unrecorded, TrackedOrder.SystemReasonNamed(TrackedOrder.UnrecordedCancelReason));
        Assert.Null(TrackedOrder.SystemReasonNamed(Reason));
        Assert.Null(TrackedOrder.SystemReasonNamed(null));
        Assert.Equal(
            [TrackedOrder.ChannelCancelReason, TrackedOrder.UnrecordedCancelReason],
            TrackedOrder.SystemCancelReasons
        );
    }

    // ─── The command ─────────────────────────────────────────────────────────

    private static readonly CancelTrackedOrderCommandValidator Validator = new(new FakeLocalizer());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TheCommand_NeedsAReason(string? reason) =>
        Validator
            .TestValidate(new CancelTrackedOrderCommand(1, reason!, null))
            .ShouldHaveValidationErrorFor(x => x.Reason);

    [Fact]
    public void TheCommand_HoldsReasonAndNoteToTheirColumns()
    {
        Validator
            .TestValidate(new CancelTrackedOrderCommand(1, new string('a', OrderChoice.NameMaxLength), null))
            .ShouldNotHaveValidationErrorFor(x => x.Reason);
        Validator
            .TestValidate(new CancelTrackedOrderCommand(1, new string('a', OrderChoice.NameMaxLength + 1), null))
            .ShouldHaveValidationErrorFor(x => x.Reason);
        Validator
            .TestValidate(new CancelTrackedOrderCommand(1, Reason, new string('b', TrackedOrder.CancelNoteMaxLength)))
            .ShouldNotHaveValidationErrorFor(x => x.Note);
        Validator
            .TestValidate(
                new CancelTrackedOrderCommand(1, Reason, new string('b', TrackedOrder.CancelNoteMaxLength + 1))
            )
            .ShouldHaveValidationErrorFor(x => x.Note);
    }

    private async Task<int> SaveAsync(FakeCurrentUser tenant, TrackedOrder order)
    {
        await using var db = fixture.CreateContext(tenant);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task<Result> CancelAsync(FakeCurrentUser tenant, int id, string reason, string? note = null)
    {
        await using var write = fixture.CreateContext(tenant);
        return await new CancelTrackedOrderCommandHandler(
            write,
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(new CancelTrackedOrderCommand(id, reason, note), CancellationToken.None);
    }

    private async Task<TrackedOrderDetailDto> DetailAsync(FakeCurrentUser tenant, int id)
    {
        await using var read = fixture.CreateContext(tenant);
        var detail = await new GetTrackedOrderQueryHandler(read, tenant, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrderQuery(id),
            CancellationToken.None
        );
        return detail.Value;
    }

    /// <summary>Adds an entry to the tenant's list, or renames and switches one — what the settings screen does.</summary>
    private async Task<Result<int>> SaveReasonAsync(FakeCurrentUser tenant, int? id, string name, bool isActive = true)
    {
        await using var write = fixture.CreateContext(tenant);
        return await new SaveCancelReasonCommandHandler(write).Handle(
            new SaveCancelReasonCommand(id, name, isActive),
            CancellationToken.None
        );
    }

    private async Task<Result> DeleteReasonAsync(FakeCurrentUser tenant, int id)
    {
        await using var write = fixture.CreateContext(tenant);
        return await new DeleteCancelReasonCommandHandler(write).Handle(
            new DeleteCancelReasonCommand(id),
            CancellationToken.None
        );
    }

    /// <summary>The entry of this name in the tenant's list, retired or not.</summary>
    private async Task<int> ReasonIdAsync(FakeCurrentUser tenant, string name)
    {
        await using var read = fixture.CreateContext(tenant);
        return (await read.OrderCancelReasons.SingleAsync(r => r.Name == name)).Id;
    }

    private async Task<List<(string Name, bool IsActive)>> ReasonsAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        return [.. (await read.OrderCancelReasons.AsNoTracking().ToListAsync()).Select(r => (r.Name, r.IsActive))];
    }

    private async Task<OrderTrackingSetupDto> SetupAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        var setup = await new GetOrderTrackingSetupQueryHandler(
            read,
            new FixedTimeProvider(Now),
            Options.Create(new DhlExportOptions())
        ).Handle(new GetOrderTrackingSetupQuery(), CancellationToken.None);
        Assert.True(setup.IsSuccess);
        return setup.Value;
    }

    [RequiresDockerFact]
    public async Task TheCommand_StoresReasonAndNote_AndTheDrawerReadsThemBack()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());

        Assert.True((await CancelAsync(tenant, id, Reason, Note)).IsSuccess);

        var detail = await DetailAsync(tenant, id);
        Assert.Equal(Reason, detail.Order.CancelReason);
        Assert.Equal(Note, detail.Order.CancelNote);
        Assert.Equal(Reason, detail.Events[0].Detail);
        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal((int?)await ReasonIdAsync(tenant, Reason), order.CancelReasonId);
        Assert.Null(order.CancelSystemReason);
    }

    [RequiresDockerFact]
    public async Task AnOpenOrder_ReadsNoReasonAndNoNote()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());

        var detail = await DetailAsync(tenant, id);

        Assert.Null(detail.Order.CancelReason);
        Assert.Null(detail.Order.CancelNote);
    }

    /// <summary>The reason is the list's, like the payment note: what is typed, or the system's own, is refused.</summary>
    [RequiresDockerFact]
    public async Task AReasonNotOnTheTenantsList_IsRefusedOnTheReasonField_AndTheOrderStaysOpen()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());

        foreach (
            var typed in new[]
            {
                "Canım istemedi",
                TrackedOrder.ChannelCancelReason,
                TrackedOrder.UnrecordedCancelReason,
                "",
                "   ",
            }
        )
        {
            var refused = await CancelAsync(tenant, id, typed);

            Assert.Equal(
                ["Validation.OrderTracking.CancelReason.NotListed"],
                refused.Error.ValidationErrors!["Reason"]
            );
        }

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal(TrackedOrderStatus.Open, order.Status);
        Assert.Null(order.CancelReasonId);
        Assert.Null(order.CancelSystemReason);
    }

    /// <summary>The list is one entry per name as the database compares text: another case of the words is the same entry.</summary>
    [RequiresDockerFact]
    public async Task AReasonInAnotherCase_IsTheSameEntry()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());

        Assert.True((await CancelAsync(tenant, id, Reason.ToUpper(new CultureInfo("tr-TR")))).IsSuccess);

        await using var read = fixture.CreateContext(tenant);
        Assert.Equal(
            (int?)await ReasonIdAsync(tenant, Reason),
            (await read.TrackedOrders.SingleAsync(o => o.Id == id)).CancelReasonId
        );
        Assert.Equal(OrderCancelReason.Defaults.Count, (await ReasonsAsync(tenant)).Count);
    }

    /// <summary>A tenant that never chose a reason has no entry: the first cancel makes it the defaults, all in use.</summary>
    [RequiresDockerFact]
    public async Task ATenantWithNoReasons_CancelsWithTheDefaultReasons()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());

        Assert.True((await CancelAsync(tenant, id, OtherReason)).IsSuccess);

        var expected = OrderCancelReason.Defaults.Select(name => (name, true)).Order().ToList();
        Assert.Equal(expected, (await ReasonsAsync(tenant)).Order().ToList());
    }

    /// <summary>
    /// A tenant whose every entry is turned off (the migration retires the reasons old orders hold) starts with the
    /// defaults too, but never makes a name twice or brings a retired one back.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATenantWhoseReasonsAreAllRetired_GetsTheDefaultsItLacks_AndTheRetiredOneStaysRetired()
    {
        var tenant = FakeCurrentUser.ATenant();
        await fixture.CancelReasonAsync(tenant, Reason, isActive: false);
        var id = await SaveAsync(tenant, Typed());

        Assert.True((await CancelAsync(tenant, id, OtherReason)).IsSuccess);

        var reasons = await ReasonsAsync(tenant);
        Assert.Equal(OrderCancelReason.Defaults.Count, reasons.Count);
        var expected = OrderCancelReason.Defaults.Select(name => (name, name != Reason)).Order().ToList();
        Assert.Equal(expected, reasons.Order().ToList());
        // The retired one is no longer picked, as before.
        var other = await SaveAsync(tenant, Typed(2));
        Assert.NotNull((await CancelAsync(tenant, other, Reason)).Error.ValidationErrors);
    }

    /// <summary>Two first calls at the same moment make the defaults once between them: the second reads what the first wrote.</summary>
    [RequiresDockerFact]
    public async Task TwoFirstCallsAtTheSameMoment_MakeTheDefaultsOnce()
    {
        var tenant = FakeCurrentUser.ATenant();

        await Task.WhenAll(
            Enumerable
                .Range(0, 2)
                .Select(async _ =>
                {
                    await using var db = fixture.CreateContext(tenant);
                    await OrderChoiceStore.EnsureCancelReasonsAsync(db, CancellationToken.None);
                })
        );

        Assert.Equal(OrderCancelReason.Defaults.Count, (await ReasonsAsync(tenant)).Count);
    }

    [RequiresDockerFact]
    public async Task TheOwnersList_IsTheRule_ARenamedReasonIsPickedByItsNewWordsOnly()
    {
        var tenant = FakeCurrentUser.ATenant();
        var first = await SaveAsync(tenant, Typed(1));
        var second = await SaveAsync(tenant, Typed(2));
        Assert.True((await CancelAsync(tenant, first, OtherReason)).IsSuccess);
        var entry = await ReasonIdAsync(tenant, Reason);

        Assert.True((await SaveReasonAsync(tenant, entry, "Kuyumcu kapalı")).IsSuccess);

        Assert.True((await CancelAsync(tenant, second, "Kuyumcu kapalı")).IsSuccess);
        Assert.Equal((int?)entry, (await ReadOrderAsync(tenant, second)).CancelReasonId);
        var third = await SaveAsync(tenant, Typed(3));
        Assert.NotNull((await CancelAsync(tenant, third, Reason)).Error.ValidationErrors);
    }

    private async Task<TrackedOrder> ReadOrderAsync(FakeCurrentUser tenant, int id)
    {
        await using var read = fixture.CreateContext(tenant);
        return await read.TrackedOrders.AsNoTracking().SingleAsync(o => o.Id == id);
    }

    /// <summary>An entry the owner turned off is picked no more — and is the same words if it is turned on again.</summary>
    [RequiresDockerFact]
    public async Task ARetiredReason_IsRefused_UntilItIsTurnedOnAgain()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());
        var entry = (await SetupAsync(tenant)).Choices.CancelReasons.Single(r => r.Name == OtherReason).Id;

        Assert.True((await SaveReasonAsync(tenant, entry, OtherReason, isActive: false)).IsSuccess);
        Assert.Equal(
            ["Validation.OrderTracking.CancelReason.NotListed"],
            (await CancelAsync(tenant, id, OtherReason)).Error.ValidationErrors!["Reason"]
        );

        Assert.True((await SaveReasonAsync(tenant, entry, OtherReason, isActive: true)).IsSuccess);
        Assert.True((await CancelAsync(tenant, id, OtherReason)).IsSuccess);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsList_IsNotThisTenants()
    {
        var tenant = FakeCurrentUser.ATenant();
        var other = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());
        Assert.True((await SaveReasonAsync(other, null, "Başka dükkânın nedeni")).IsSuccess);
        var theirs = await ReasonIdAsync(other, "Başka dükkânın nedeni");

        Assert.NotNull((await CancelAsync(tenant, id, "Başka dükkânın nedeni")).Error.ValidationErrors);
        Assert.True((await CancelAsync(tenant, id, Reason)).IsSuccess);
        // Nor can this tenant rename, turn off or delete an entry of the other's.
        Assert.Equal(OrderTrackingErrors.ChoiceNotFound, (await SaveReasonAsync(tenant, theirs, "Ele geçirildi")).Error);
        Assert.Equal(OrderTrackingErrors.ChoiceNotFound, (await DeleteReasonAsync(tenant, theirs)).Error);
        Assert.Contains(("Başka dükkânın nedeni", true), await ReasonsAsync(other));
    }

    // ─── The table ───────────────────────────────────────────────────────────

    private static string Cancelled => ((int)TrackedOrderStatus.Cancelled).ToString(CultureInfo.InvariantCulture);

    private static string Digits(int number) => number.ToString(CultureInfo.InvariantCulture);

    private async Task<Exception?> RefusedAsync(FakeCurrentUser tenant, string statement)
    {
        await using var db = fixture.CreateContext(tenant);
        return await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync(statement));
    }

    private static string Order(int id, string set) => "UPDATE TrackedOrders SET " + set + " WHERE Id = " + Digits(id);

    /// <summary>The domain and the validator can be skipped by a script; the table cannot.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesACancelledOrder_WithNoReason_OrWithBothKinds()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());
        var entry = (await fixture.CancelReasonAsync(tenant)).Id;

        var noReason = await RefusedAsync(tenant, Order(id, $"Status = {Cancelled}"));
        var onlyANote = await RefusedAsync(tenant, Order(id, $"Status = {Cancelled}, CancelNote = N'not'"));
        var bothKinds = await RefusedAsync(
            tenant,
            Order(id, $"Status = {Cancelled}, CancelReasonId = {Digits(entry)}, CancelSystemReason = 1")
        );

        Assert.Contains("CK_TrackedOrders_CancelReason", noReason?.Message);
        Assert.Contains("CK_TrackedOrders_CancelReason", onlyANote?.Message);
        Assert.Contains("CK_TrackedOrders_CancelReason", bothKinds?.Message);
    }

    [RequiresDockerFact]
    public async Task TheTable_RefusesAReasonOrANote_OnAnOrderThatIsNotCancelled()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());
        var entry = (await fixture.CancelReasonAsync(tenant)).Id;

        var reason = await RefusedAsync(tenant, Order(id, $"CancelReasonId = {Digits(entry)}"));
        var system = await RefusedAsync(tenant, Order(id, "CancelSystemReason = 1"));
        var note = await RefusedAsync(tenant, Order(id, "CancelNote = N'not'"));

        Assert.Contains("CK_TrackedOrders_CancelReason", reason?.Message);
        Assert.Contains("CK_TrackedOrders_CancelReason", system?.Message);
        Assert.Contains("CK_TrackedOrders_CancelReason", note?.Message);
    }

    [RequiresDockerFact]
    public async Task TheTable_TakesACancelWithItsReason_OrTheSystemsOwn_WithOrWithoutANote()
    {
        var tenant = FakeCurrentUser.ATenant();
        var first = await SaveAsync(tenant, Typed(1));
        var second = await SaveAsync(tenant, Typed(2));
        var ikas = await SaveAsync(tenant, Typed(3));
        var unrecorded = await SaveAsync(tenant, Typed(4));
        var entry = Digits((await fixture.CancelReasonAsync(tenant)).Id);

        Assert.Null(await RefusedAsync(tenant, Order(first, $"Status = {Cancelled}, CancelReasonId = {entry}")));
        Assert.Null(
            await RefusedAsync(
                tenant,
                Order(second, $"Status = {Cancelled}, CancelReasonId = {entry}, CancelNote = N'not'")
            )
        );
        Assert.Null(await RefusedAsync(tenant, Order(ikas, $"Status = {Cancelled}, CancelSystemReason = 1")));
        Assert.Null(await RefusedAsync(tenant, Order(unrecorded, $"Status = {Cancelled}, CancelSystemReason = 2")));
    }

    /// <summary>The order holds its reason by the pair (tenant, id): another tenant's entry is no entry of this one.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesAnotherTenantsReason()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());
        var theirs = (await fixture.CancelReasonAsync(FakeCurrentUser.ATenant())).Id;

        var refused = await RefusedAsync(
            tenant,
            Order(id, $"Status = {Cancelled}, CancelReasonId = {Digits(theirs)}")
        );

        Assert.Contains("FOREIGN KEY", refused?.Message);
    }

    /// <summary>An entry an order holds is turned off, never deleted: the table refuses the delete for a script too.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesToDeleteAReasonAnOrderHolds()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed());
        Assert.True((await CancelAsync(tenant, id, Reason)).IsSuccess);
        var entry = await ReasonIdAsync(tenant, Reason);

        var refused = await RefusedAsync(tenant, "DELETE FROM OrderCancelReasons WHERE Id = " + Digits(entry));

        Assert.Contains("REFERENCE constraint", refused?.Message);
        Assert.Contains((Reason, true), await ReasonsAsync(tenant));
    }

    /// <summary>One name once in a tenant's list, whatever its case, and once in each tenant's own.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesTheSameNameTwiceInOneTenant_ButNotInTwo()
    {
        var tenant = FakeCurrentUser.ATenant();
        await fixture.CancelReasonAsync(tenant, Reason);

        await using (var db = fixture.CreateContext(tenant))
        {
            db.OrderCancelReasons.Add(OrderCancelReason.Create(Reason.ToUpper(new CultureInfo("tr-TR"))));
            var again = await Record.ExceptionAsync(() => db.SaveChangesAsync());

            Assert.Contains("IX_OrderCancelReasons_TenantId_Name", again?.InnerException?.Message);
        }
        Assert.Equal(Reason, (await fixture.CancelReasonAsync(FakeCurrentUser.ATenant(), Reason)).Name);
    }

    // ─── The tenant's list of reasons ────────────────────────────────────────

    [Fact]
    public void TheDefaultReasons_AreSeveralShortLines_EachOnceAsTheDatabaseComparesText()
    {
        Assert.NotEmpty(OrderCancelReason.Defaults);
        Assert.All(OrderCancelReason.Defaults, name => Assert.InRange(name.Length, 1, OrderChoice.NameMaxLength));
        Assert.Equal(
            OrderCancelReason.Defaults.Count,
            OrderCancelReason.Defaults.Distinct(StringComparer.Create(new CultureInfo("tr-TR"), ignoreCase: true)).Count()
        );
        // None is the words of a system reason: one the tenant could never tell from ikas's.
        Assert.DoesNotContain(TrackedOrder.ChannelCancelReason, OrderCancelReason.Defaults);
        Assert.DoesNotContain(TrackedOrder.UnrecordedCancelReason, OrderCancelReason.Defaults);
    }

    [Fact]
    public void AReasonsName_IsKeptTrimmed()
    {
        var reason = OrderCancelReason.Create("  Kuyumcu kapalı ");
        Assert.Equal("Kuyumcu kapalı", reason.Name);
        Assert.True(reason.IsActive);

        reason.Update(" Dükkân kapalı  ", isActive: false);

        Assert.Equal("Dükkân kapalı", reason.Name);
        Assert.False(reason.IsActive);
    }

    [Fact]
    public void AReasonsName_IsRequired_AndHeldToItsColumn()
    {
        var validator = new SaveCancelReasonCommandValidator(new FakeLocalizer());

        validator.TestValidate(new SaveCancelReasonCommand(null, "  ", true)).ShouldHaveValidationErrorFor(x => x.Name);
        validator.TestValidate(new SaveCancelReasonCommand(null, "", true)).ShouldHaveValidationErrorFor(x => x.Name);
        validator
            .TestValidate(new SaveCancelReasonCommand(null, new string('a', OrderChoice.NameMaxLength + 1), true))
            .ShouldHaveValidationErrorFor(x => x.Name);
        validator
            .TestValidate(new SaveCancelReasonCommand(null, new string('a', OrderChoice.NameMaxLength), true))
            .ShouldNotHaveValidationErrorFor(x => x.Name);
    }

    [RequiresDockerFact]
    public async Task TheSetup_ReadsTheDefaultsForABrandNewTenant_AndTheSystemsOwnReasons()
    {
        var tenant = FakeCurrentUser.ATenant();

        var setup = await SetupAsync(tenant);

        Assert.Equal(
            OrderCancelReason.Defaults.Order(StringComparer.Ordinal).ToList(),
            setup.Choices.CancelReasons.Select(r => r.Name).Order(StringComparer.Ordinal).ToList()
        );
        Assert.All(setup.Choices.CancelReasons, r => Assert.True(r.IsActive));
        Assert.Empty(setup.Choices.PaymentNotes);
        Assert.Equal(
            [TrackedOrder.ChannelCancelReason, TrackedOrder.UnrecordedCancelReason],
            setup.SystemCancelReasons
        );
    }

    /// <summary>An added entry comes back with the setup beside the others: its words trimmed, its id the order will hold.</summary>
    [RequiresDockerFact]
    public async Task AnAddedReason_IsKeptTrimmed_AndComesBackWithTheSetup()
    {
        var tenant = FakeCurrentUser.ATenant();

        var added = await SaveReasonAsync(tenant, null, "  Kuyumcu kapalı ");

        Assert.True(added.IsSuccess);
        var setup = await SetupAsync(tenant);
        Assert.Contains(new OrderChoiceDto(added.Value, "Kuyumcu kapalı", true), setup.Choices.CancelReasons);
        // Beside the defaults the first save made for a tenant that had none: its list is never empty.
        Assert.Equal(OrderCancelReason.Defaults.Count + 1, setup.Choices.CancelReasons.Count);
        var names = setup.Choices.CancelReasons.Select(r => r.Name).ToList();
        Assert.Equal(names.Order(StringComparer.Create(new CultureInfo("tr-TR"), true)).ToList(), names);
    }

    [RequiresDockerFact]
    public async Task ARenamedAndSwitchedReason_KeepsItsId_AndComesBackWithTheSetup()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = (await SaveReasonAsync(tenant, null, "Kuyumcu kapalı")).Value;

        var saved = await SaveReasonAsync(tenant, id, " Dükkân kapalı ", isActive: false);

        Assert.Equal(id, saved.Value);
        Assert.Contains(
            new OrderChoiceDto(id, "Dükkân kapalı", false),
            (await SetupAsync(tenant)).Choices.CancelReasons
        );
    }

    /// <summary>A name is once in the list as the database compares text, a retired entry included.</summary>
    [RequiresDockerFact]
    public async Task AReasonName_IsOnceInTheList_RetiredOnesAndOtherCaseIncluded()
    {
        var tenant = FakeCurrentUser.ATenant();
        Assert.True((await SaveReasonAsync(tenant, null, "Kuyumcu kapalı")).IsSuccess);
        var retired = (await SaveReasonAsync(tenant, null, "Dükkân kapalı")).Value;
        Assert.True((await SaveReasonAsync(tenant, retired, "Dükkân kapalı", isActive: false)).IsSuccess);
        var theOther = await ReasonIdAsync(tenant, "Kuyumcu kapalı");

        var again = await SaveReasonAsync(tenant, null, "Kuyumcu kapalı");
        var otherCase = await SaveReasonAsync(tenant, null, "KUYUMCU KAPALI");
        var retiredOne = await SaveReasonAsync(tenant, null, "Dükkân kapalı");
        var renamedOnto = await SaveReasonAsync(tenant, theOther, "Dükkân kapalı");

        Assert.Equal(OrderTrackingErrors.DuplicateName, again.Error);
        Assert.Equal(OrderTrackingErrors.DuplicateName, otherCase.Error);
        Assert.Equal(OrderTrackingErrors.DuplicateName, retiredOne.Error);
        Assert.Equal(OrderTrackingErrors.DuplicateName, renamedOnto.Error);
        // An entry saved under its own name is no duplicate of itself.
        Assert.True((await SaveReasonAsync(tenant, theOther, "Kuyumcu kapalı")).IsSuccess);
    }

    /// <summary>
    /// "ikas'ta iptal edildi" is the system's own: an entry of the tenant's under those words would be filtered and counted
    /// as the system's, whatever its case.
    /// </summary>
    [RequiresDockerFact]
    public async Task AReasonNamedLikeASystemOne_IsRefused_WhateverItsCase()
    {
        var tenant = FakeCurrentUser.ATenant();

        foreach (
            var name in new[]
            {
                TrackedOrder.ChannelCancelReason,
                $"  {TrackedOrder.UnrecordedCancelReason}  ",
                "İKAS'TA İPTAL EDİLDİ",
            }
        )
            Assert.Equal(OrderTrackingErrors.SystemReasonName, (await SaveReasonAsync(tenant, null, name)).Error);

        Assert.DoesNotContain(await ReasonsAsync(tenant), r => TrackedOrder.IsSystemReasonName(r.Name));
    }

    [RequiresDockerFact]
    public async Task AReasonMissingFromTheList_IsNotFound_WhenSavedOrDeleted()
    {
        var tenant = FakeCurrentUser.ATenant();

        Assert.Equal(OrderTrackingErrors.ChoiceNotFound, (await SaveReasonAsync(tenant, 123456789, "Hayalet")).Error);
        Assert.Equal(OrderTrackingErrors.ChoiceNotFound, (await DeleteReasonAsync(tenant, 123456789)).Error);
    }

    /// <summary>The list is never emptied of what a cancel can be picked from: the last entry in use is neither turned off nor deleted.</summary>
    [RequiresDockerFact]
    public async Task TheLastReasonInUse_IsNeitherTurnedOffNorDeleted_UntilAnotherIsInUse()
    {
        var tenant = FakeCurrentUser.ATenant();
        var all = (await SetupAsync(tenant)).Choices.CancelReasons;
        var last = all[0];
        foreach (var other in all.Skip(1))
            Assert.True((await SaveReasonAsync(tenant, other.Id, other.Name, isActive: false)).IsSuccess);

        var turnedOff = await SaveReasonAsync(tenant, last.Id, last.Name, isActive: false);
        var deleted = await DeleteReasonAsync(tenant, last.Id);

        Assert.Equal(OrderTrackingErrors.LastCancelReason, turnedOff.Error);
        Assert.Equal(OrderTrackingErrors.LastCancelReason, deleted.Error);
        Assert.Contains((last.Name, true), await ReasonsAsync(tenant));
        // Renaming it, or saving it as it is, is no way out of the list: it stays in use.
        Assert.True((await SaveReasonAsync(tenant, last.Id, "Kuyumcu kapalı", isActive: true)).IsSuccess);
        // A retired one is not the last: it goes freely, no order holding it.
        Assert.True((await DeleteReasonAsync(tenant, all[1].Id)).IsSuccess);
        // Another turned on again, the first may go off.
        Assert.True((await SaveReasonAsync(tenant, all[2].Id, all[2].Name, isActive: true)).IsSuccess);
        Assert.True((await SaveReasonAsync(tenant, last.Id, "Kuyumcu kapalı", isActive: false)).IsSuccess);
    }

    /// <summary>An entry an order holds is turned off, never deleted: the order still reads it, so the delete is refused with the count.</summary>
    [RequiresDockerFact]
    public async Task AReasonAnOrderHolds_IsNotDeleted_ButOneNoOrderHoldsIs()
    {
        var tenant = FakeCurrentUser.ATenant();
        Assert.True((await CancelAsync(tenant, await SaveAsync(tenant, Typed(1)), Reason)).IsSuccess);
        Assert.True((await CancelAsync(tenant, await SaveAsync(tenant, Typed(2)), Reason)).IsSuccess);
        var held = await ReasonIdAsync(tenant, Reason);
        var free = await ReasonIdAsync(tenant, OtherReason);

        var refused = await DeleteReasonAsync(tenant, held);
        var deleted = await DeleteReasonAsync(tenant, free);

        Assert.Equal(OrderTrackingErrors.ChoiceInUse(2).Code, refused.Error.Code);
        Assert.Equal(2, Assert.Single(refused.Error.MessageArgs!));
        Assert.True(deleted.IsSuccess);
        var left = await ReasonsAsync(tenant);
        Assert.Contains((Reason, true), left);
        Assert.DoesNotContain(left, r => r.Name == OtherReason);
    }

    /// <summary>A cancelled order of a web shop that holds only ikas's reason holds no entry, so it never keeps one from being deleted.</summary>
    [RequiresDockerFact]
    public async Task AnOrderIkasCancelled_HoldsNoEntry_SoItNeverBlocksADelete()
    {
        var tenant = FakeCurrentUser.ATenant();
        await SaveAsync(tenant, Web(1, TrackedOrderStatus.Cancelled));
        var entry = (await SaveReasonAsync(tenant, null, "Kuyumcu kapalı")).Value;

        Assert.True((await DeleteReasonAsync(tenant, entry)).IsSuccess);
    }

    // ─── The list, the sheet and the report ──────────────────────────────────

    private async Task<(FakeCurrentUser Tenant, int Vazgecti, int Odeme, int Ikas, int Open)> TenantWithCancelsAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        var vazgecti = await SaveAsync(tenant, Typed(1));
        var odeme = await SaveAsync(tenant, Typed(2));
        var odeme2 = await SaveAsync(tenant, Typed(3));
        var ikas = await SaveAsync(tenant, Web(4, TrackedOrderStatus.Cancelled));
        var open = await SaveAsync(tenant, Typed(5));
        Assert.True((await CancelAsync(tenant, vazgecti, Reason, Note)).IsSuccess);
        Assert.True((await CancelAsync(tenant, odeme, OtherReason)).IsSuccess);
        Assert.True((await CancelAsync(tenant, odeme2, OtherReason)).IsSuccess);
        return (tenant, vazgecti, odeme, ikas, open);
    }

    private async Task<string> NumbersAsync(FakeCurrentUser tenant, string? reason)
    {
        await using var read = fixture.CreateContext(tenant);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { CancelReason = reason, PageSize = 50 },
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return string.Join(',', page.Value.Items.Select(o => o.Number).Order());
    }

    private async Task<TrackedOrderListItemDto> ListedAsync(FakeCurrentUser tenant, int number)
    {
        await using var read = fixture.CreateContext(tenant);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { PageSize = 50 },
            CancellationToken.None
        );
        return page.Value.Items.Single(o => o.Number == number);
    }

    private async Task<IReadOnlyList<ReportReasonDto>> ReportedAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        var result = await new GetOrderTrackingReportQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetOrderTrackingReportQuery(ReportPeriod.Last30Days),
            CancellationToken.None
        );
        Assert.True(result.IsSuccess);
        Assert.Equal(result.Value.Current.Cancelled, result.Value.CancelReasons.Sum(r => r.Orders));
        return result.Value.CancelReasons;
    }

    /// <summary>One value of the list, matched as the database compares text — the same filter as the payment note.</summary>
    [RequiresDockerFact]
    public async Task TheList_FiltersByReason_ExactlyAndForTheSystemsOwnToo()
    {
        var (tenant, _, _, _, _) = await TenantWithCancelsAsync();

        Assert.Equal("1", await NumbersAsync(tenant, Reason));
        Assert.Equal("2,3", await NumbersAsync(tenant, OtherReason));
        Assert.Equal("4", await NumbersAsync(tenant, TrackedOrder.ChannelCancelReason));
        Assert.Equal("", await NumbersAsync(tenant, TrackedOrder.UnrecordedCancelReason));
        Assert.Equal("", await NumbersAsync(tenant, "Canım istemedi"));
        Assert.Equal("1,2,3,4,5", await NumbersAsync(tenant, null));
    }

    /// <summary>
    /// What the migration wrote for an order cancelled before reasons were asked for: the system's "Neden kaydedilmemiş",
    /// no entry of the list — read and filtered by its words, and never taken for a tenant's entry of the same words.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnUnrecordedCancel_ReadsItsWords_AndTheFilterFindsIt()
    {
        var (tenant, _, _, _, open) = await TenantWithCancelsAsync();
        Assert.Null(await RefusedAsync(tenant, Order(open, $"Status = {Cancelled}, CancelSystemReason = 2")));

        Assert.Equal("5", await NumbersAsync(tenant, TrackedOrder.UnrecordedCancelReason));
        Assert.Equal(TrackedOrder.UnrecordedCancelReason, (await ListedAsync(tenant, 5)).CancelReason);
        Assert.Equal(TrackedOrder.UnrecordedCancelReason, (await DetailAsync(tenant, open)).Order.CancelReason);
        Assert.Equal(TrackedOrder.ChannelCancelReason, (await ListedAsync(tenant, 4)).CancelReason);
    }

    /// <summary>The order holds its entry by id, so renaming it renames it on the list, the filter, the drawer and the sheet.</summary>
    [RequiresDockerFact]
    public async Task ARenamedReason_ReadsRenamedOnEveryOrderThatHoldsIt()
    {
        var (tenant, vazgecti, _, _, _) = await TenantWithCancelsAsync();
        var entry = await ReasonIdAsync(tenant, Reason);

        Assert.Equal(entry, (await SaveReasonAsync(tenant, entry, "Kuyumcu kapalı")).Value);

        Assert.Equal("Kuyumcu kapalı", (await ListedAsync(tenant, 1)).CancelReason);
        Assert.Equal("Kuyumcu kapalı", (await DetailAsync(tenant, vazgecti)).Order.CancelReason);
        Assert.Equal("1", await NumbersAsync(tenant, "Kuyumcu kapalı"));
        Assert.Equal("", await NumbersAsync(tenant, Reason));
        // The step the cancel made says what it said that day.
        Assert.Contains((await DetailAsync(tenant, vazgecti)).Events, e => e.Detail == Reason);
    }

    /// <summary>Turned off, an entry stays on the orders that hold it and the list's filter still finds them.</summary>
    [RequiresDockerFact]
    public async Task ARetiredReason_StillReadsOnItsOrders_AndTheFilterStillFindsThem()
    {
        var (tenant, vazgecti, _, _, _) = await TenantWithCancelsAsync();

        Assert.True(
            (await SaveReasonAsync(tenant, await ReasonIdAsync(tenant, Reason), Reason, isActive: false)).IsSuccess
        );

        Assert.Equal(Reason, (await ListedAsync(tenant, 1)).CancelReason);
        Assert.Equal(Reason, (await DetailAsync(tenant, vazgecti)).Order.CancelReason);
        Assert.Equal("1", await NumbersAsync(tenant, Reason));
        Assert.Equal("2,3", await NumbersAsync(tenant, OtherReason));
    }

    private sealed class SheetCells : IExportBuilder
    {
        public List<Dictionary<string, object?>> Rows { get; } = [];

        public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
        {
            Rows.AddRange(rows.Select(r => columns.ToDictionary(c => c.Header, c => c.Selector(r))));
            return [];
        }
    }

    [RequiresDockerFact]
    public async Task TheSheet_HasTheReasonAndTheNote_AndFiltersByTheReason()
    {
        var (tenant, _, _, _, _) = await TenantWithCancelsAsync();
        var sheet = new SheetCells();

        await using var read = fixture.CreateContext(tenant);
        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(new ExportTrackedOrdersQuery { CancelReason = Reason }, CancellationToken.None);

        Assert.True(exported.IsSuccess);
        var row = Assert.Single(sheet.Rows);
        Assert.Equal(Reason, row["Export.OrderTracking.CancelReason"]);
        Assert.Equal(Note, row["Export.OrderTracking.CancelNote"]);
    }

    /// <summary>The sheet names the entry in its words now, as the list does: a rename reaches the file too.</summary>
    [RequiresDockerFact]
    public async Task TheSheet_ReadsARenamedReasonInItsNewWords()
    {
        var (tenant, _, _, _, _) = await TenantWithCancelsAsync();
        await SaveReasonAsync(tenant, await ReasonIdAsync(tenant, Reason), "Kuyumcu kapalı");
        var sheet = new SheetCells();

        await using var read = fixture.CreateContext(tenant);
        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(new ExportTrackedOrdersQuery { CancelReason = "Kuyumcu kapalı" }, CancellationToken.None);

        Assert.True(exported.IsSuccess);
        Assert.Equal("Kuyumcu kapalı", Assert.Single(sheet.Rows)["Export.OrderTracking.CancelReason"]);
    }

    /// <summary>The report counts the window's cancelled sales by reason — the same sales its cancelled figure adds up.</summary>
    [RequiresDockerFact]
    public async Task TheReport_CountsTheCancelledSalesByReason_MostFirst_AndAgreesWithItsCancelledFigure()
    {
        var (tenant, _, _, _, _) = await TenantWithCancelsAsync();

        Assert.Equal(
            [
                new ReportReasonDto(OtherReason, 2),
                new ReportReasonDto(TrackedOrder.ChannelCancelReason, 1),
                new ReportReasonDto(Reason, 1),
            ],
            await ReportedAsync(tenant)
        );
    }

    /// <summary>The report reads the reasons' words now: renaming an entry renames it for every order, and turning it off changes nothing.</summary>
    [RequiresDockerFact]
    public async Task TheReport_CountsByTheReasonsWordsNow_ARenameFollows_AndARetireDoesNot()
    {
        var (tenant, _, _, _, open) = await TenantWithCancelsAsync();
        await SaveReasonAsync(tenant, await ReasonIdAsync(tenant, Reason), "Kuyumcu kapalı");
        await SaveReasonAsync(tenant, await ReasonIdAsync(tenant, OtherReason), OtherReason, isActive: false);
        Assert.Null(await RefusedAsync(tenant, Order(open, $"Status = {Cancelled}, CancelSystemReason = 2")));

        Assert.Equal(
            [
                new ReportReasonDto(OtherReason, 2),
                new ReportReasonDto(TrackedOrder.ChannelCancelReason, 1),
                new ReportReasonDto("Kuyumcu kapalı", 1),
                new ReportReasonDto(TrackedOrder.UnrecordedCancelReason, 1),
            ],
            await ReportedAsync(tenant)
        );
    }
}
