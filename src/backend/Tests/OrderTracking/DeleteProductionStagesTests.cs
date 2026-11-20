using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Orders.SetLinesStage;
using KuyumSmart.Application.OrderTracking.Setup.CountProductionStagePieces;
using KuyumSmart.Application.OrderTracking.Setup.DeleteProductionStages;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Any stage goes, one or many at once, in use or not: the pieces on it keep its name, and the delete is quiet — no
/// history line, no order's last activity moves. The counts are what the confirmation says before it happens.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DeleteProductionStagesTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(int number, int quantity = 1) =>
        TrackedOrder
            .Enter(
                number,
                Now,
                new OrderCustomer("Ayşe Yılmaz", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, quantity, 1000m, new LineAttributes("N K C"))],
                1,
                Now
            )
            .Value;

    /// <summary>A stage and an open order whose one piece stands on it (moved there at <see cref="Now"/>).</summary>
    private async Task<(int StageId, int OrderId, int LineId)> StageWithAPieceAsync(
        FakeCurrentUser user,
        string name,
        int orderNumber
    )
    {
        await using var db = fixture.CreateContext(user);
        var stage = ProductionStage.Create(name, 1, StageColor.Orange);
        db.ProductionStages.Add(stage);
        var order = Order(orderNumber);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        var line = order.Lines.Single().Id;
        var moved = await new SetTrackedOrderLinesStageCommandHandler(db, new FixedTimeProvider(Now)).Handle(
            new SetTrackedOrderLinesStageCommand([line], stage.Id),
            CancellationToken.None
        );
        Assert.True(moved.IsSuccess);
        return (stage.Id, order.Id, line);
    }

    private async Task<Result<int>> DeleteAsync(FakeCurrentUser user, params int[] stageIds)
    {
        await using var db = fixture.CreateContext(user);
        return await new DeleteProductionStagesCommandHandler(db).Handle(
            new DeleteProductionStagesCommand(stageIds),
            CancellationToken.None
        );
    }

    private async Task<TrackedOrderLine> PieceAsync(FakeCurrentUser user, int lineId)
    {
        await using var read = fixture.CreateContext(user);
        return await read.TrackedOrders.SelectMany(o => o.Lines).SingleAsync(l => l.Id == lineId);
    }

    [RequiresDockerFact]
    public async Task AStageNoPieceStandsOn_IsDeleted()
    {
        var user = FakeCurrentUser.ATenant();
        int stageId;
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("Deneme", 1, StageColor.Orange);
            db.ProductionStages.Add(stage);
            await db.SaveChangesAsync();
            stageId = stage.Id;
        }

        var result = await DeleteAsync(user, stageId);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value);
        await using var read = fixture.CreateContext(user);
        Assert.False(await read.ProductionStages.AnyAsync(s => s.Id == stageId));
    }

    [RequiresDockerFact]
    public async Task AStagePiecesStandOn_IsDeleted_AndThePiecesKeepItsName()
    {
        var user = FakeCurrentUser.ATenant();
        var (stageId, _, lineId) = await StageWithAPieceAsync(user, "P18", 1);

        var result = await DeleteAsync(user, stageId);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value);
        await using var read = fixture.CreateContext(user);
        Assert.False(await read.ProductionStages.AnyAsync(s => s.Id == stageId));
        var piece = await read.TrackedOrders.SelectMany(o => o.Lines).SingleAsync(l => l.Id == lineId);
        // Fails if: the handler deletes without the bulk update (the FK refuses) or nulls StageSetAt.
        Assert.Null(piece.ProductionStageId);
        Assert.Equal("P18", piece.RetiredStageName);
        Assert.Equal(Now, piece.StageSetAt);
    }

    [RequiresDockerFact]
    public async Task TheDelete_WritesNoStep_AndMovesNoOrdersLastActivity()
    {
        var user = FakeCurrentUser.ATenant();
        var (stageId, orderId, lineId) = await StageWithAPieceAsync(user, "P18", 1);
        TrackedOrder before;
        await using (var read = fixture.CreateContext(user))
            before = await read.TrackedOrders.Include(o => o.Events).SingleAsync(o => o.Id == orderId);

        var result = await DeleteAsync(user, stageId);

        await using var after = fixture.CreateContext(user);
        var order = await after.TrackedOrders.Include(o => o.Events).SingleAsync(o => o.Id == orderId);
        // Fails if: the delete does nothing (it must run, and run quietly), or goes through TrackedOrder.SetLinesStage
        // or SaveChanges on the orders.
        Assert.True(result.IsSuccess);
        var piece = await PieceAsync(user, lineId);
        Assert.Null(piece.ProductionStageId);
        Assert.Equal("P18", piece.RetiredStageName);
        Assert.Equal(before.Events.Count, order.Events.Count);
        Assert.Equal(before.LastActivityAt, order.LastActivityAt);
        Assert.Equal(before.LastModified, order.LastModified);
    }

    [RequiresDockerFact]
    public async Task ARenamedStage_LeavesTheNameItHadWhenDeleted()
    {
        var user = FakeCurrentUser.ATenant();
        var (stageId, _, lineId) = await StageWithAPieceAsync(user, "P18", 1);
        await using (var db = fixture.CreateContext(user))
        {
            var renamed = await new SaveProductionStageCommandHandler(db).Handle(
                new SaveProductionStageCommand(stageId, "P18 bitti", 0, StageColor.Orange),
                CancellationToken.None
            );
            Assert.True(renamed.IsSuccess);
        }

        await DeleteAsync(user, stageId);

        // Fails if: the name is copied when the stage is set rather than when it goes.
        Assert.Equal("P18 bitti", (await PieceAsync(user, lineId)).RetiredStageName);
    }

    [RequiresDockerFact]
    public async Task SeveralStages_EachLeaveTheirOwnName()
    {
        var user = FakeCurrentUser.ATenant();
        var (p18, _, p18Line) = await StageWithAPieceAsync(user, "P18", 1);
        var (cila, _, cilaLine) = await StageWithAPieceAsync(user, "Cila", 2);

        var result = await DeleteAsync(user, p18, cila);

        Assert.Equal(2, result.Value);
        // Fails if: the bulk update writes one name to every piece.
        Assert.Equal("P18", (await PieceAsync(user, p18Line)).RetiredStageName);
        Assert.Equal("Cila", (await PieceAsync(user, cilaLine)).RetiredStageName);
    }

    [RequiresDockerFact]
    public async Task NoStageFound_IsRefused()
    {
        var result = await DeleteAsync(FakeCurrentUser.ATenant(), int.MaxValue);

        // Fails if: a delete that finds no stage answers success, or another error, instead of StageNotFound.
        Assert.True(result.IsFailure);
        Assert.Equal(OrderTrackingErrors.StageNotFound, result.Error);
    }

    /// <summary>
    /// An old delivered order keeps where it was made, and a cancelled one too: finished orders are the reason a stage
    /// can be deleted at all, and their pieces are not passed over.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePiecesOfADeliveredAndACancelledOrder_KeepTheStageName_AndLoseItsId()
    {
        var user = FakeCurrentUser.ATenant();
        var reason = await fixture.CancelReasonAsync(user);
        int stageId;
        int deliveredLine;
        int cancelledLine;
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange);
            db.ProductionStages.Add(stage);
            var delivered = Order(1);
            var cancelled = Order(2);
            db.TrackedOrders.AddRange(delivered, cancelled);
            await db.SaveChangesAsync();
            stageId = stage.Id;
            deliveredLine = delivered.Lines.Single().Id;
            cancelledLine = cancelled.Lines.Single().Id;
            // Both pieces stand on the stage before their orders are closed: a cancelled order's pieces are not moved.
            var moved = await new SetTrackedOrderLinesStageCommandHandler(db, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLinesStageCommand([deliveredLine, cancelledLine], stageId),
                CancellationToken.None
            );
            Assert.Equal(new SetLinesStageResult(2, 0), moved.Value);
            delivered.RecordShipment(new OrderShipment("DHL", "1", null, Now, Now.AddDays(1)), Now);
            cancelled.Cancel(Now, reason);
            await db.SaveChangesAsync();
            Assert.Equal(TrackedOrderStatus.Delivered, delivered.Status);
            Assert.Equal(TrackedOrderStatus.Cancelled, cancelled.Status);
        }

        var result = await DeleteAsync(user, stageId);

        // Fails if: the bulk update is narrowed to open orders (a finished order's piece would keep the id of a stage
        // that is gone, and the FK would refuse the delete), or it drops StageSetAt.
        Assert.True(result.IsSuccess);
        foreach (var lineId in new[] { deliveredLine, cancelledLine })
        {
            var piece = await PieceAsync(user, lineId);
            Assert.Null(piece.ProductionStageId);
            Assert.Equal("P18", piece.RetiredStageName);
            Assert.Equal(Now, piece.StageSetAt);
        }
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsStage_IsNeitherDeletedNorItsPiecesTouched()
    {
        var tenantA = FakeCurrentUser.ATenant();
        var tenantB = FakeCurrentUser.ATenant();
        var (aStage, _, aLine) = await StageWithAPieceAsync(tenantA, "P18", 1);
        var (bStage, _, bLine) = await StageWithAPieceAsync(tenantB, "Cila", 1);

        var result = await DeleteAsync(tenantB, bStage, aStage);

        // Fails if: the bulk update or the delete leaves the tenant filter (Set<>().IgnoreQueryFilters(), raw SQL).
        Assert.Equal(1, result.Value);
        await using (var readA = fixture.CreateContext(tenantA))
            Assert.True(await readA.ProductionStages.AnyAsync(s => s.Id == aStage));
        var aPiece = await PieceAsync(tenantA, aLine);
        Assert.Equal(aStage, aPiece.ProductionStageId);
        Assert.Null(aPiece.RetiredStageName);
        var bPiece = await PieceAsync(tenantB, bLine);
        Assert.Null(bPiece.ProductionStageId);
        Assert.Equal("Cila", bPiece.RetiredStageName);
    }

    /// <summary>
    /// The confirmation's numbers are pieces as the list ticks them (lines, not quantities) and those on open orders —
    /// a delivered or cancelled order's piece is counted in the first and not in the second.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCount_IsPieces_AndThoseOnOpenOrders()
    {
        var tenantA = FakeCurrentUser.ATenant();
        var tenantB = FakeCurrentUser.ATenant();
        var reason = await fixture.CancelReasonAsync(tenantA);
        int stageId;
        await using (var db = fixture.CreateContext(tenantA))
        {
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange);
            db.ProductionStages.Add(stage);
            TrackedOrder[] orders = [Order(1, quantity: 3), Order(2), Order(3), Order(4)];
            db.TrackedOrders.AddRange(orders);
            await db.SaveChangesAsync();
            stageId = stage.Id;
            // Every piece stands on the stage before its order is delivered or cancelled.
            var moved = await new SetTrackedOrderLinesStageCommandHandler(db, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLinesStageCommand([.. orders.Select(o => o.Lines.Single().Id)], stageId),
                CancellationToken.None
            );
            Assert.Equal(new SetLinesStageResult(4, 0), moved.Value);
            orders[2].RecordShipment(new OrderShipment("DHL", "1", null, Now, Now.AddDays(1)), Now);
            orders[3].Cancel(Now, reason);
            await db.SaveChangesAsync();
            Assert.Equal(TrackedOrderStatus.Delivered, orders[2].Status);
            Assert.Equal(TrackedOrderStatus.Cancelled, orders[3].Status);
        }

        var (bStage, _, _) = await StageWithAPieceAsync(tenantB, "Cila", 1);

        await using var read = fixture.CreateContext(tenantA);
        var counted = await new CountProductionStagePiecesQueryHandler(read).Handle(
            new CountProductionStagePiecesQuery([stageId, bStage]),
            CancellationToken.None
        );

        // Fails if: it sums Quantity (6, 4), ignores Status, or counts another tenant's pieces.
        Assert.Equal(new StagePiecesDto(4, 2), counted.Value);
    }

    [Fact]
    public void TheDelete_TakesOneToAThousandStages_EachOnce()
    {
        var deleting = new DeleteProductionStagesCommandValidator(new FakeLocalizer());
        var counting = new CountProductionStagePiecesQueryValidator(new FakeLocalizer());
        var tooMany = Enumerable.Range(1, DeleteProductionStagesCommandValidator.MaxStages + 1).ToArray();

        // Fails if: a rule is dropped from either validator, or the two stop agreeing on the cap.
        deleting.TestValidate(new DeleteProductionStagesCommand([])).ShouldHaveValidationErrorFor(x => x.StageIds);
        deleting.TestValidate(new DeleteProductionStagesCommand(tooMany)).ShouldHaveValidationErrorFor(x => x.StageIds);
        deleting.TestValidate(new DeleteProductionStagesCommand([3, 3])).ShouldHaveValidationErrorFor(x => x.StageIds);
        deleting.TestValidate(new DeleteProductionStagesCommand([3, 0])).ShouldHaveValidationErrorFor("StageIds[1]");
        deleting.TestValidate(new DeleteProductionStagesCommand([3])).ShouldNotHaveAnyValidationErrors();

        counting.TestValidate(new CountProductionStagePiecesQuery([])).ShouldHaveValidationErrorFor(x => x.StageIds);
        counting
            .TestValidate(new CountProductionStagePiecesQuery(tooMany))
            .ShouldHaveValidationErrorFor(x => x.StageIds);
        counting
            .TestValidate(new CountProductionStagePiecesQuery([3, 3]))
            .ShouldHaveValidationErrorFor(x => x.StageIds);
        counting.TestValidate(new CountProductionStagePiecesQuery([3, 0])).ShouldHaveValidationErrorFor("StageIds[1]");
        counting.TestValidate(new CountProductionStagePiecesQuery([3])).ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>Every list of stages reads them in Turkish alphabetical order, not in the order they were added.</summary>
    [RequiresDockerFact]
    public async Task TheSetup_ListsTheStagesAlphabetically()
    {
        var user = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(user))
        {
            db.ProductionStages.AddRange(
                ProductionStage.Create("P18", 0, StageColor.Orange),
                ProductionStage.Create("Çizimde", 1, StageColor.Orange),
                ProductionStage.Create("Gecikti aranıp onay alınacak", 2, StageColor.Orange),
                ProductionStage.Create("Cilada", 3, StageColor.Orange)
            );
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(user);
        var setup = (
            await new GetOrderTrackingSetupQueryHandler(
                read,
                new FixedTimeProvider(Now),
                Options.Create(new DhlExportOptions())
            ).Handle(
                new GetOrderTrackingSetupQuery(),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal(["Cilada", "Çizimde", "Gecikti aranıp onay alınacak", "P18"], setup.Stages.Select(s => s.Name));
    }
}
