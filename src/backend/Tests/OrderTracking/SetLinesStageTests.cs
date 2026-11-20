using KuyumSmart.Application.OrderTracking.Orders.SetLinesStage;
using KuyumSmart.Application.OrderTracking.Orders.SetLineStage;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The list's "tick and set": pieces of several orders move to one stage at once. A cancelled order's pieces are passed
/// over and counted, never a reason to refuse the rest.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class SetLinesStageTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(int number) =>
        TrackedOrder
            .Enter(
                number,
                Now,
                new OrderCustomer("Ayşe Yılmaz", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1000m, new LineAttributes("N K C"))],
                1,
                Now
            )
            .Value;

    [RequiresDockerFact]
    public async Task ABatch_SkipsACancelledOrdersPieces_AndMovesTheRest()
    {
        var user = FakeCurrentUser.ATenant();
        int stageId;
        int openLine;
        int cancelledLine;
        var reason = await fixture.CancelReasonAsync(user);
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange);
            db.ProductionStages.Add(stage);
            var open = Order(1);
            var cancelled = Order(2);
            cancelled.Cancel(Now, reason);
            db.TrackedOrders.AddRange(open, cancelled);
            await db.SaveChangesAsync();
            (stageId, openLine, cancelledLine) = (stage.Id, open.Lines.Single().Id, cancelled.Lines.Single().Id);
        }

        await using (var db = fixture.CreateContext(user))
        {
            var result = await new SetTrackedOrderLinesStageCommandHandler(db, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLinesStageCommand([openLine, cancelledLine], stageId),
                CancellationToken.None
            );

            Assert.True(result.IsSuccess);
            Assert.Equal(new SetLinesStageResult(1, 1), result.Value);
        }

        await using (var read = fixture.CreateContext(user))
        {
            var lines = await read.TrackedOrders.SelectMany(o => o.Lines).ToDictionaryAsync(l => l.Id);
            Assert.Equal(stageId, lines[openLine].ProductionStageId);
            Assert.Equal(Now, lines[openLine].StageSetAt);
            Assert.Null(lines[cancelledLine].ProductionStageId);
        }
    }

    /// <summary>
    /// "Aşama verilmemiş" for a piece whose stage was deleted is a real change — it clears the name the piece kept — and
    /// the order says so, as it does for any stage the tenant gives.
    /// </summary>
    [RequiresDockerFact]
    public async Task NoStage_ForAPieceOnADeletedStage_ClearsTheName_AndRecordsAStep()
    {
        var user = FakeCurrentUser.ATenant();
        var later = Now.AddHours(2);
        int line;
        await using (var db = fixture.CreateContext(user))
        {
            var order = Order(1);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            line = order.Lines.Single().Id;
            await db.OnDeletedStageAsync(line, "03/11 PUNTA");
        }

        await using (var write = fixture.CreateContext(user))
        {
            var result = await new SetTrackedOrderLinesStageCommandHandler(write, new FixedTimeProvider(later)).Handle(
                new SetTrackedOrderLinesStageCommand([line], null),
                CancellationToken.None
            );

            Assert.Equal(new SetLinesStageResult(1, 0), result.Value);
        }

        await using var read = fixture.CreateContext(user);
        var saved = await read.TrackedOrders.Include(o => o.Lines).Include(o => o.Events).SingleAsync();
        var piece = saved.Lines.Single();
        // Fails if: SetLinesStage still skips on ProductionStageId == null alone.
        Assert.Null(piece.RetiredStageName);
        Assert.Null(piece.StageSetAt);
        Assert.Equal(TrackedOrderEventKind.StageChanged, saved.Events.Last().Kind);
        Assert.Equal(later, saved.LastActivityAt);
    }

    /// <summary>The drawer's one-piece move gives a piece on a deleted stage a stage again, and the old name goes.</summary>
    [RequiresDockerFact]
    public async Task AStage_ForAPieceOnADeletedStage_ReplacesTheName()
    {
        var user = FakeCurrentUser.ATenant();
        int stageId;
        int orderId;
        int line;
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange);
            db.ProductionStages.Add(stage);
            var order = Order(1);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            (stageId, orderId, line) = (stage.Id, order.Id, order.Lines.Single().Id);
            await db.OnDeletedStageAsync(line, "03/11 PUNTA");
        }

        await using (var write = fixture.CreateContext(user))
        {
            var result = await new SetTrackedOrderLineStageCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLineStageCommand(orderId, line, stageId),
                CancellationToken.None
            );

            Assert.True(result.IsSuccess);
        }

        await using var read = fixture.CreateContext(user);
        var piece = (await read.TrackedOrders.Include(o => o.Lines).SingleAsync()).Lines.Single();
        Assert.Equal(stageId, piece.ProductionStageId);
        // Fails if: SetStage leaves RetiredStageName behind.
        Assert.Null(piece.RetiredStageName);
        Assert.Equal(Now, piece.StageSetAt);
    }

    /// <summary>A piece that has no stage and no name is already at "none": asking again is no step.</summary>
    [RequiresDockerFact]
    public async Task NoStage_ForAPieceWithNone_IsNoStep()
    {
        var user = FakeCurrentUser.ATenant();
        int line;
        await using (var db = fixture.CreateContext(user))
        {
            var order = Order(1);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            line = order.Lines.Single().Id;
        }

        await using (var write = fixture.CreateContext(user))
        {
            var result = await new SetTrackedOrderLinesStageCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLinesStageCommand([line], null),
                CancellationToken.None
            );

            Assert.True(result.IsSuccess);
        }

        await using var read = fixture.CreateContext(user);
        // The one step is the order's own creation.
        // Fails if: IsAtStage(null) answers false for a piece with no stage and no name.
        Assert.Single((await read.TrackedOrders.Include(o => o.Events).SingleAsync()).Events);
    }

    /// <summary>A stage id the tenant has no stage for is refused, for the list's batch as for the drawer.</summary>
    [RequiresDockerFact]
    public async Task AStageThatIsGone_IsRefused()
    {
        var user = FakeCurrentUser.ATenant();
        int line;
        await using (var db = fixture.CreateContext(user))
        {
            var order = Order(1);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            line = order.Lines.Single().Id;
        }

        await using var write = fixture.CreateContext(user);
        var result = await new SetTrackedOrderLinesStageCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new SetTrackedOrderLinesStageCommand([line], int.MaxValue),
            CancellationToken.None
        );

        // Fails if: NameAsync stops refusing an id the tenant has no stage for.
        Assert.Equal(OrderTrackingErrors.StageNotFound, result.Error);
    }

    /// <summary>
    /// A parcel that has left — shipped, delivered, returned — is no reason to pass its pieces over: a delivered order's
    /// move with the open one's when the page's "tick all" takes them in.
    /// </summary>
    [RequiresDockerFact]
    public async Task ABatch_MovesADeliveredOrdersPieces()
    {
        var user = FakeCurrentUser.ATenant();
        int stageId;
        int openLine;
        int deliveredLine;
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange);
            db.ProductionStages.Add(stage);
            var open = Order(1);
            var delivered = Order(2);
            delivered.RecordShipment(new OrderShipment("DHL", "1", null, Now, Now.AddDays(1)), Now);
            db.TrackedOrders.AddRange(open, delivered);
            await db.SaveChangesAsync();
            (stageId, openLine, deliveredLine) = (stage.Id, open.Lines.Single().Id, delivered.Lines.Single().Id);
        }

        await using (var write = fixture.CreateContext(user))
        {
            var result = await new SetTrackedOrderLinesStageCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLinesStageCommand([openLine, deliveredLine], stageId),
                CancellationToken.None
            );

            Assert.Equal(new SetLinesStageResult(2, 0), result.Value);
        }

        await using var read = fixture.CreateContext(user);
        var order = await read.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 2);
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal(stageId, order.Lines.Single().ProductionStageId);
    }
}
