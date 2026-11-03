using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Orders.SetLinesStage;
using KuyumSmart.Application.OrderTracking.Setup.DeleteProductionStage;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A stage added by mistake goes; one a piece stands on stays — the tenant turns it off ("Kullanımda") instead, so the
/// piece still reads where it is.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DeleteProductionStageTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);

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
    public async Task AStageNoPieceStandsOn_IsDeleted()
    {
        var user = FakeCurrentUser.ATenant();
        int stageId;
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("Deneme", 1, StageColor.Orange, true);
            db.ProductionStages.Add(stage);
            await db.SaveChangesAsync();
            stageId = stage.Id;
        }

        await using (var db = fixture.CreateContext(user))
        {
            var result = await new DeleteProductionStageCommandHandler(db).Handle(
                new DeleteProductionStageCommand(stageId),
                CancellationToken.None
            );
            Assert.True(result.IsSuccess);
        }

        await using var read = fixture.CreateContext(user);
        Assert.False(await read.ProductionStages.AnyAsync(s => s.Id == stageId));
    }

    [RequiresDockerFact]
    public async Task AStageAPieceStandsOn_IsRefused_AndStays()
    {
        var user = FakeCurrentUser.ATenant();
        int stageId;
        await using (var db = fixture.CreateContext(user))
        {
            var stage = ProductionStage.Create("P18", 1, StageColor.Orange, true);
            db.ProductionStages.Add(stage);
            var order = Order(1);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            stageId = stage.Id;
            await new SetTrackedOrderLinesStageCommandHandler(db, new FixedTimeProvider(Now)).Handle(
                new SetTrackedOrderLinesStageCommand([order.Lines.Single().Id], stageId),
                CancellationToken.None
            );
        }

        await using (var db = fixture.CreateContext(user))
        {
            var result = await new DeleteProductionStageCommandHandler(db).Handle(
                new DeleteProductionStageCommand(stageId),
                CancellationToken.None
            );
            Assert.Equal(OrderTrackingErrors.StageInUse(1).Code, result.Error.Code);
            Assert.Equal([1], result.Error.MessageArgs);
        }

        await using var read = fixture.CreateContext(user);
        Assert.True(await read.ProductionStages.AnyAsync(s => s.Id == stageId));
    }

    /// <summary>Every list of stages reads them in Turkish alphabetical order, not in the order they were added.</summary>
    [RequiresDockerFact]
    public async Task TheSetup_ListsTheStagesAlphabetically()
    {
        var user = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(user))
        {
            db.ProductionStages.AddRange(
                ProductionStage.Create("P18", 0, StageColor.Orange, true),
                ProductionStage.Create("Çizimde", 1, StageColor.Orange, true),
                ProductionStage.Create("Gecikti aranıp onay alınacak", 2, StageColor.Orange, true),
                ProductionStage.Create("Cilada", 3, StageColor.Orange, true)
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
