using KuyumSmart.Application.OrderTracking.Orders.SetLinesStage;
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
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange, true);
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

    /// <summary>A retired stage takes no new pieces, as the single-piece move refuses it.</summary>
    [RequiresDockerFact]
    public async Task ARetiredStage_IsRefused()
    {
        var user = FakeCurrentUser.ATenant();
        int stageId;
        int line;
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("Eski", 1, StageColor.Orange, false);
            db.ProductionStages.Add(stage);
            var order = Order(1);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            (stageId, line) = (stage.Id, order.Lines.Single().Id);
        }

        await using var write = fixture.CreateContext(user);
        var result = await new SetTrackedOrderLinesStageCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new SetTrackedOrderLinesStageCommand([line], stageId),
            CancellationToken.None
        );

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
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange, true);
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
