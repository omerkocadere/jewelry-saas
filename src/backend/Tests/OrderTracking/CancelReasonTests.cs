using System.Globalization;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Reports;
using KuyumSmart.Application.OrderTracking.Reports.GetOrderTrackingReport;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A cancelled order always says why — one of the shop's own list, so the order list filters by it and the report counts
/// it exactly — and the same rule holds at every layer: the dialog, the domain and the table. A free-text note sits
/// beside the reason, never in place of it.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CancelReasonTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The first of the reasons a new shop starts with.</summary>
    private static readonly string Reason = OrderTrackingSettings.DefaultCancelReasons[0];

    private static readonly string OtherReason = OrderTrackingSettings.DefaultCancelReasons[1];

    private const string Note = "Telefonda söyledi, kargo bekliyordu";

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
    public void ACancel_KeepsReasonAndNoteTrimmed_AndRepeatsTheReasonOnItsStep()
    {
        var order = Typed();

        Assert.True(order.Cancel(Now, $"  {Reason} ", $" {Note}  ").IsSuccess);

        Assert.Equal(Reason, order.CancelReason);
        Assert.Equal(Note, order.CancelNote);
        Assert.Equal((TrackedOrderEventKind.Cancelled, Reason), (order.Events.Last().Kind, order.Events.Last().Detail));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ACancelWithNoReason_IsRefused_AndChangesNothing(string? reason)
    {
        var order = Typed();
        var steps = order.Events.Count;

        Assert.Equal(OrderTrackingErrors.CancelReasonRequired, order.Cancel(Now, reason, Note).Error);

        Assert.Equal(TrackedOrderStatus.Open, order.Status);
        Assert.Null(order.CancelledAt);
        Assert.Null(order.CancelReason);
        Assert.Null(order.CancelNote);
        Assert.Equal(steps, order.Events.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TheNote_IsOptional(string? note)
    {
        var order = Typed();

        Assert.True(order.Cancel(Now, Reason, note).IsSuccess);

        Assert.Null(order.CancelNote);
    }

    [Fact]
    public void AReasonAndANote_AreCutToTheirColumns()
    {
        var order = Typed();

        order.Cancel(
            Now,
            new string('a', TrackedOrder.CancelReasonMaxLength + 50),
            new string('b', TrackedOrder.CancelNoteMaxLength + 50)
        );

        Assert.Equal(TrackedOrder.CancelReasonMaxLength, order.CancelReason!.Length);
        Assert.Equal(TrackedOrder.CancelNoteMaxLength, order.CancelNote!.Length);
    }

    [Fact]
    public void AnOrderThatIsCancelledAlready_KeepsItsFirstReasonAndNote()
    {
        var order = Typed();
        order.Cancel(Now, Reason, Note);

        Assert.Equal(OrderTrackingErrors.Cancelled, order.Cancel(Now.AddHours(1), OtherReason, "Başka not").Error);

        Assert.Equal(Reason, order.CancelReason);
        Assert.Equal(Note, order.CancelNote);
    }

    [Fact]
    public void ReopeningAnOrder_TakesReasonAndNoteOff_ButTheStepKeepsTheReason()
    {
        var order = Typed();
        order.Cancel(Now, Reason, Note);

        Assert.True(order.Reopen(Now.AddHours(1)).IsSuccess);

        Assert.Null(order.CancelReason);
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

        Assert.Null(web.CancelReason);
        Assert.Null(web.CancelNote);
        Assert.Null(typed.CancelReason);
        Assert.Null(typed.CancelNote);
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
            Assert.Equal(TrackedOrder.ChannelCancelReason, order.CancelReason);
            Assert.Null(order.CancelNote);
        }
    }

    /// <summary>The sync reads the whole order again, and the shop's reason and note are not its to overwrite.</summary>
    [Fact]
    public void TheSync_LeavesTheShopsReasonAndNoteAlone()
    {
        var unmarked = Web(1);
        unmarked.Cancel(Now, Reason, Note);
        var marked = Web(2);
        marked.SetMarkedUpdated(true, Now);
        marked.Cancel(Now, Reason, Note);

        var later = Now.AddDays(1);
        unmarked.ApplyChannel(Channel(1, TrackedOrderStatus.Open, changedAt: later), later);
        marked.ApplyChannel(Channel(2, TrackedOrderStatus.Cancelled, changedAt: later), later);
        // ikas cancelling it afterwards changes only its own status: the shop's reason stands.
        unmarked.ApplyChannel(Channel(1, TrackedOrderStatus.Cancelled, changedAt: later.AddHours(1)), later.AddHours(1));

        foreach (var order in new[] { unmarked, marked })
        {
            Assert.Equal(Reason, order.CancelReason);
            Assert.Equal(Note, order.CancelNote);
        }
    }

    [Fact]
    public void AReopenedWebOrder_IkasCancelsLater_SaysIkasDid_WithNoNote()
    {
        var order = Web();
        order.Cancel(Now, Reason, Note);
        Assert.True(order.Reopen(Now.AddHours(1)).IsSuccess);

        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(1, TrackedOrderStatus.Cancelled, changedAt: later), later);

        Assert.Equal(TrackedOrder.ChannelCancelReason, order.CancelReason);
        Assert.Null(order.CancelNote);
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
            .TestValidate(new CancelTrackedOrderCommand(1, new string('a', TrackedOrder.CancelReasonMaxLength), null))
            .ShouldNotHaveValidationErrorFor(x => x.Reason);
        Validator
            .TestValidate(
                new CancelTrackedOrderCommand(1, new string('a', TrackedOrder.CancelReasonMaxLength + 1), null)
            )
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

    private async Task<int> SaveAsync(FakeCurrentUser shop, TrackedOrder order)
    {
        await using var db = fixture.CreateContext(shop);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task<Result> CancelAsync(FakeCurrentUser shop, int id, string reason, string? note = null)
    {
        await using var write = fixture.CreateContext(shop);
        return await new CancelTrackedOrderCommandHandler(write, new FakeLocalizer(), new FixedTimeProvider(Now)).Handle(
            new CancelTrackedOrderCommand(id, reason, note),
            CancellationToken.None
        );
    }

    private async Task<TrackedOrderDetailDto> DetailAsync(FakeCurrentUser shop, int id)
    {
        await using var read = fixture.CreateContext(shop);
        var detail = await new GetTrackedOrderQueryHandler(read, shop, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrderQuery(id),
            CancellationToken.None
        );
        return detail.Value;
    }

    private async Task SetReasonsAsync(FakeCurrentUser shop, params string[] reasons)
    {
        await using var write = fixture.CreateContext(shop);
        var saved = await new SetOrderChoicesCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new SetOrderChoicesCommand { CancelReasonChoices = reasons },
            CancellationToken.None
        );
        Assert.True(saved.IsSuccess);
    }

    [RequiresDockerFact]
    public async Task TheCommand_StoresReasonAndNote_AndTheDrawerReadsThemBack()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Typed());

        Assert.True((await CancelAsync(shop, id, Reason, Note)).IsSuccess);

        var detail = await DetailAsync(shop, id);
        Assert.Equal(Reason, detail.Order.CancelReason);
        Assert.Equal(Note, detail.Order.CancelNote);
        Assert.Equal(Reason, detail.Events[0].Detail);
    }

    [RequiresDockerFact]
    public async Task AnOpenOrder_ReadsNoReasonAndNoNote()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Typed());

        var detail = await DetailAsync(shop, id);

        Assert.Null(detail.Order.CancelReason);
        Assert.Null(detail.Order.CancelNote);
    }

    /// <summary>The reason is the list's, like the payment note: what is typed, or the system's own, is refused.</summary>
    [RequiresDockerFact]
    public async Task AReasonNotOnTheShopsList_IsRefusedOnTheReasonField_AndTheOrderStaysOpen()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Typed());

        foreach (var typed in new[] { "Canım istemedi", TrackedOrder.ChannelCancelReason, Reason.ToUpperInvariant() })
        {
            var refused = await CancelAsync(shop, id, typed);

            Assert.Equal(
                ["Validation.OrderTracking.CancelReason.NotListed"],
                refused.Error.ValidationErrors!["Reason"]
            );
        }

        await using var read = fixture.CreateContext(shop);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal(TrackedOrderStatus.Open, order.Status);
        Assert.Null(order.CancelReason);
    }

    /// <summary>A shop that never opened the settings has no row: the one a cancel makes starts with the default list.</summary>
    [RequiresDockerFact]
    public async Task AShopWithNoSettingsRow_CancelsWithTheDefaultReasons()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Typed());

        Assert.True((await CancelAsync(shop, id, OtherReason)).IsSuccess);

        await using var read = fixture.CreateContext(shop);
        Assert.Equal(OrderTrackingSettings.DefaultCancelReasons, (await read.OrderTrackingSettings.SingleAsync()).CancelReasonChoices);
    }

    [RequiresDockerFact]
    public async Task TheOwnersList_IsTheRule_ARenamedReasonIsAcceptedAndTheDroppedOneIsNot()
    {
        var shop = FakeCurrentUser.AShop();
        var first = await SaveAsync(shop, Typed(1));
        var second = await SaveAsync(shop, Typed(2));
        await SetReasonsAsync(shop, "Kuyumcu kapalı");

        Assert.True((await CancelAsync(shop, first, "Kuyumcu kapalı")).IsSuccess);
        Assert.NotNull((await CancelAsync(shop, second, Reason)).Error.ValidationErrors);
    }

    [RequiresDockerFact]
    public async Task AnotherShopsList_IsNotThisShops()
    {
        var shop = FakeCurrentUser.AShop();
        var other = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Typed());
        await SetReasonsAsync(other, "Başka dükkânın nedeni");

        Assert.NotNull((await CancelAsync(shop, id, "Başka dükkânın nedeni")).Error.ValidationErrors);
        Assert.True((await CancelAsync(shop, id, Reason)).IsSuccess);
    }

    // ─── The table ───────────────────────────────────────────────────────────

    private static string Cancelled => ((int)TrackedOrderStatus.Cancelled).ToString(CultureInfo.InvariantCulture);

    private async Task<Exception?> RefusedAsync(FakeCurrentUser shop, string update)
    {
        await using var db = fixture.CreateContext(shop);
        return await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync(update));
    }

    private static string Order(int id, string set) =>
        "UPDATE TrackedOrders SET " + set + " WHERE Id = " + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>The domain and the validator can be skipped by a script; the table cannot.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesACancelledOrder_WithNoReason()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Typed());

        var noReason = await RefusedAsync(shop, Order(id, $"Status = {Cancelled}"));
        var emptyReason = await RefusedAsync(shop, Order(id, $"Status = {Cancelled}, CancelReason = N''"));
        var onlyANote = await RefusedAsync(shop, Order(id, $"Status = {Cancelled}, CancelNote = N'not'"));

        Assert.Contains("CK_TrackedOrders_CancelReason", noReason?.Message);
        Assert.Contains("CK_TrackedOrders_CancelReason", emptyReason?.Message);
        Assert.Contains("CK_TrackedOrders_CancelReason", onlyANote?.Message);
    }

    [RequiresDockerFact]
    public async Task TheTable_RefusesAReasonOrANote_OnAnOrderThatIsNotCancelled()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Typed());

        var reason = await RefusedAsync(shop, Order(id, "CancelReason = N'Müşteri vazgeçti'"));
        var note = await RefusedAsync(shop, Order(id, "CancelNote = N'not'"));

        Assert.Contains("CK_TrackedOrders_CancelReason", reason?.Message);
        Assert.Contains("CK_TrackedOrders_CancelReason", note?.Message);
    }

    [RequiresDockerFact]
    public async Task TheTable_TakesACancelWithItsReason_WithOrWithoutANote()
    {
        var shop = FakeCurrentUser.AShop();
        var first = await SaveAsync(shop, Typed(1));
        var second = await SaveAsync(shop, Typed(2));

        Assert.Null(await RefusedAsync(shop, Order(first, $"Status = {Cancelled}, CancelReason = N'Müşteri vazgeçti'")));
        Assert.Null(
            await RefusedAsync(
                shop,
                Order(second, $"Status = {Cancelled}, CancelReason = N'Müşteri vazgeçti', CancelNote = N'not'")
            )
        );
    }

    [RequiresDockerFact]
    public async Task TheTable_RefusesAnEmptyListOfReasons()
    {
        var shop = FakeCurrentUser.AShop();
        await SetReasonsAsync(shop, "Müşteri vazgeçti");

        var refused = await RefusedAsync(
            shop,
            "UPDATE OrderTrackingSettings SET CancelReasonChoices = N'[]' WHERE TenantId = "
                + shop.TenantId!.Value.ToString(CultureInfo.InvariantCulture)
        );

        Assert.Contains("CK_OrderTrackingSettings_CancelReasons", refused?.Message);
    }

    // ─── The shop's ready-made reasons ───────────────────────────────────────

    [Fact]
    public void ANewShop_StartsWithTheDefaultReasons()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        Assert.Equal(OrderTrackingSettings.DefaultCancelReasons, settings.CancelReasonChoices);
        Assert.NotEmpty(settings.CancelReasonChoices);
    }

    [Fact]
    public void ReadyReasons_AreKeptTrimmed_WithoutBlanksOrRepeats_InTheirOrder()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        settings.SetChoices([], [], [], ["  Müşteri vazgeçti ", "", "Ödeme gelmedi", "Müşteri vazgeçti"], 10);

        Assert.Equal(["Müşteri vazgeçti", "Ödeme gelmedi"], settings.CancelReasonChoices);
    }

    /// <summary>The list is never empty: handed none, the shop keeps the one it has.</summary>
    [Fact]
    public void AnEmptiedList_LeavesTheShopTheOneItHas()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);
        settings.SetChoices([], [], [], ["Kuyumcu kapalı"], 10);

        foreach (var none in new[] { Array.Empty<string>(), ["", "   "] })
        {
            settings.SetChoices([], [], [], none, 10);

            Assert.Equal(["Kuyumcu kapalı"], settings.CancelReasonChoices);
        }
    }

    [Fact]
    public void ReadyReasons_AreHeldToTheSameLimitsAsTheOtherLists_AndMayNotBeNone()
    {
        var validator = new SetOrderChoicesCommandValidator(new FakeLocalizer());

        validator
            .TestValidate(
                new SetOrderChoicesCommand
                {
                    CancelReasonChoices = [.. Enumerable.Repeat("x", OrderTrackingSettings.ChoicesMax + 1)],
                }
            )
            .ShouldHaveValidationErrorFor(x => x.CancelReasonChoices);
        validator
            .TestValidate(
                new SetOrderChoicesCommand
                {
                    CancelReasonChoices = [new string('a', OrderTrackingSettings.ChoiceMaxLength + 1)],
                }
            )
            .ShouldHaveValidationErrorFor("CancelReasonChoices[0]");
        validator
            .TestValidate(new SetOrderChoicesCommand { CancelReasonChoices = [] })
            .ShouldHaveValidationErrorFor(x => x.CancelReasonChoices);
        validator
            .TestValidate(new SetOrderChoicesCommand { CancelReasonChoices = [Reason] })
            .ShouldNotHaveValidationErrorFor(x => x.CancelReasonChoices);
    }

    [RequiresDockerFact]
    public async Task TheSetup_ReadsTheDefaultsForAShopWithNoRow_AndTheSystemsOwnReasons()
    {
        var shop = FakeCurrentUser.AShop();

        await using var read = fixture.CreateContext(shop);
        var setup = await new GetOrderTrackingSetupQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetOrderTrackingSetupQuery(),
            CancellationToken.None
        );

        Assert.Equal(OrderTrackingSettings.DefaultCancelReasons, setup.Value.Choices.CancelReasonChoices);
        Assert.Equal([TrackedOrder.ChannelCancelReason, TrackedOrder.UnrecordedCancelReason], setup.Value.SystemCancelReasons);
    }

    [RequiresDockerFact]
    public async Task ReadyReasons_AreSavedAndComeBackWithTheSetup()
    {
        var shop = FakeCurrentUser.AShop();

        await SetReasonsAsync(shop, "Müşteri vazgeçti", "Kuyumcu kapalı");

        await using var read = fixture.CreateContext(shop);
        var setup = await new GetOrderTrackingSetupQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetOrderTrackingSetupQuery(),
            CancellationToken.None
        );
        Assert.Equal(["Müşteri vazgeçti", "Kuyumcu kapalı"], setup.Value.Choices.CancelReasonChoices);
    }

    // ─── The list, the sheet and the report ──────────────────────────────────

    private async Task<(FakeCurrentUser Shop, int Vazgecti, int Odeme, int Ikas, int Open)> ShopWithCancelsAsync()
    {
        var shop = FakeCurrentUser.AShop();
        var vazgecti = await SaveAsync(shop, Typed(1));
        var odeme = await SaveAsync(shop, Typed(2));
        var odeme2 = await SaveAsync(shop, Typed(3));
        var ikas = await SaveAsync(shop, Web(4, TrackedOrderStatus.Cancelled));
        var open = await SaveAsync(shop, Typed(5));
        Assert.True((await CancelAsync(shop, vazgecti, Reason, Note)).IsSuccess);
        Assert.True((await CancelAsync(shop, odeme, OtherReason)).IsSuccess);
        Assert.True((await CancelAsync(shop, odeme2, OtherReason)).IsSuccess);
        return (shop, vazgecti, odeme, ikas, open);
    }

    private async Task<string> NumbersAsync(FakeCurrentUser shop, string? reason)
    {
        await using var read = fixture.CreateContext(shop);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { CancelReason = reason, PageSize = 50 },
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return string.Join(',', page.Value.Items.Select(o => o.Number).Order());
    }

    /// <summary>One value of the list, matched as the database compares text — the same filter as the payment note.</summary>
    [RequiresDockerFact]
    public async Task TheList_FiltersByReason_ExactlyAndForTheSystemsOwnToo()
    {
        var (shop, _, _, _, _) = await ShopWithCancelsAsync();

        Assert.Equal("1", await NumbersAsync(shop, Reason));
        Assert.Equal("2,3", await NumbersAsync(shop, OtherReason));
        Assert.Equal("4", await NumbersAsync(shop, TrackedOrder.ChannelCancelReason));
        Assert.Equal("", await NumbersAsync(shop, "Canım istemedi"));
        Assert.Equal("1,2,3,4,5", await NumbersAsync(shop, null));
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
        var (shop, _, _, _, _) = await ShopWithCancelsAsync();
        var sheet = new SheetCells();

        await using var read = fixture.CreateContext(shop);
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

    /// <summary>The report counts the window's cancelled sales by reason — the same sales its cancelled figure adds up.</summary>
    [RequiresDockerFact]
    public async Task TheReport_CountsTheCancelledSalesByReason_MostFirst_AndAgreesWithItsCancelledFigure()
    {
        var (shop, _, _, _, _) = await ShopWithCancelsAsync();

        await using var read = fixture.CreateContext(shop);
        var result = await new GetOrderTrackingReportQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetOrderTrackingReportQuery(ReportPeriod.Last30Days),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(
            [
                new ReportReasonDto(OtherReason, 2),
                new ReportReasonDto(TrackedOrder.ChannelCancelReason, 1),
                new ReportReasonDto(Reason, 1),
            ],
            result.Value.CancelReasons
        );
        Assert.Equal(result.Value.Current.Cancelled, result.Value.CancelReasons.Sum(r => r.Orders));
    }
}
