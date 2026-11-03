using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using static KuyumSmart.Tests.OrderTracking.DhlParcelTestData;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// DHL's step on the order list, against a real database: the list can be narrowed to the orders at a step ("Teslim
/// edilemedi": the ones to call), and each row, and the order's detail, carries DHL's step, its sentence, its day and
/// the parcel. An order DHL holds no parcel of says none of it. Every name, number and city here is invented.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CarrierStepFilterTests(SqlServerFixture fixture)
{
    private const string UndeliveredSentence = "Teslim Edilemedi";

    private async Task<IReadOnlyList<TrackedOrderListItemDto>> ListAsync(FakeCurrentUser tenant, CarrierStep[]? steps)
    {
        await using var db = fixture.CreateContext(tenant);
        var page = await new GetTrackedOrdersQueryHandler(db, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { CarrierSteps = steps, PageSize = 50 },
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return [.. page.Value.Items];
    }

    /// <summary>An order and a parcel of DHL's at the given sentence, tied as an upload would have tied them.</summary>
    private async Task<int> TiedAsync(
        FakeCurrentUser tenant,
        int number,
        string trackingNumber,
        string sentence,
        string shortWord
    )
    {
        var orderIds = await SeedOrdersAsync(fixture, tenant, WhatsApp(number, "Ayşe Yılmaz", "Van", 1500m, ShipDay));
        var parcelIds = await SeedParcelsAsync(
            fixture,
            tenant,
            Waiting(trackingNumber, ShipDay, sentence: sentence, shortWord: shortWord)
        );
        await SeedTieAsync(fixture, tenant, parcelIds[0], orderIds[0]);
        return orderIds[0];
    }

    [RequiresDockerFact]
    public async Task FilteringUndelivered_ListsOnlyThoseOrders()
    {
        var tenant = await ATenantAsync(fixture);
        var undelivered = await TiedAsync(tenant, 1, "100000000801", UndeliveredSentence, "Devir");
        await TiedAsync(tenant, 2, "100000000802", "Teslim Edildi", "Teslim");
        await SeedOrdersAsync(fixture, tenant, WhatsApp(3, "Zeynep Arslan", "Afyon", 900m, ShipDay));

        var listed = await ListAsync(tenant, [CarrierStep.Undelivered]);

        Assert.Equal(undelivered, Assert.Single(listed).Id);
        Assert.Equal(3, (await ListAsync(tenant, null)).Count);
        Assert.Equal(3, (await ListAsync(tenant, [])).Count);
        Assert.Equal(2, (await ListAsync(tenant, [CarrierStep.Undelivered, CarrierStep.Delivered])).Count);
    }

    [RequiresDockerFact]
    public async Task TheListItem_CarriesDhlsSentence()
    {
        var tenant = await ATenantAsync(fixture);
        var tied = await TiedAsync(tenant, 1, "100000000803", UndeliveredSentence, "Devir");
        var free = (await SeedOrdersAsync(fixture, tenant, WhatsApp(2, "Zeynep Arslan", "Afyon", 900m, ShipDay)))[0];

        var listed = await ListAsync(tenant, null);
        var row = listed.Single(o => o.Id == tied);
        var parcelId = (await OrderAsync(fixture, tenant, tied)).DhlParcelId;

        Assert.Equal(CarrierStep.Undelivered, row.CarrierStep);
        Assert.Equal(UndeliveredSentence, row.CarrierStatusText);
        Assert.NotNull(row.CarrierStatusAt);
        Assert.NotNull(parcelId);
        Assert.Equal(parcelId, row.DhlParcelId);

        var bare = listed.Single(o => o.Id == free);
        Assert.Null(bare.CarrierStep);
        Assert.Null(bare.CarrierStatusText);
        Assert.Null(bare.CarrierStatusAt);
        Assert.Null(bare.DhlParcelId);

        await using var db = fixture.CreateContext(tenant);
        var detail = (
            await new GetTrackedOrderQueryHandler(db, tenant, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrderQuery(tied),
                CancellationToken.None
            )
        ).Value;
        Assert.Equal(CarrierStep.Undelivered, detail.Order.CarrierStep);
        Assert.Equal(UndeliveredSentence, detail.Order.CarrierStatusText);
        Assert.Equal(parcelId, detail.Order.DhlParcelId);
    }

    [RequiresDockerFact]
    public async Task TheSheet_HasDhlsSentence_AndFiltersByTheStep()
    {
        var tenant = await ATenantAsync(fixture);
        await TiedAsync(tenant, 1, "100000000804", UndeliveredSentence, "Devir");
        await TiedAsync(tenant, 2, "100000000805", "Teslim Edildi", "Teslim");
        var sheet = new SheetCells();

        await using var read = fixture.CreateContext(tenant);
        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(new ExportTrackedOrdersQuery { CarrierSteps = [CarrierStep.Undelivered] }, CancellationToken.None);

        Assert.True(exported.IsSuccess);
        var row = Assert.Single(sheet.Rows);
        Assert.Equal(UndeliveredSentence, row["Export.OrderTracking.DhlStatus"]);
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
}
