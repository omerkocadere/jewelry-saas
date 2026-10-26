using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Reports;
using KuyumSmart.Application.OrderTracking.Reports.GetOrderTrackingReport;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>The owner's report read from a real database: one shop's orders, their pieces and the catalogue's filing.</summary>
[Collection(SqlServerCollection.Name)]
public class GetOrderTrackingReportTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(int number, string city, int? productId, string name = "Harf Kolye") =>
        TrackedOrder
            .Enter(
                number,
                Now.AddHours(-number),
                new OrderCustomer("Naz Çalışkan", "05321112233", city, "Merkez", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(productId, null, name, null, 2, 750m, new LineAttributes(Plating: "GOLD"))],
                1,
                Now
            )
            .Value;

    private async Task<OrderTrackingReportDto> ReportAsync(FakeCurrentUser shop)
    {
        await using var read = fixture.CreateContext(shop);
        var result = await new GetOrderTrackingReportQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetOrderTrackingReportQuery(ReportPeriod.Last30Days),
            CancellationToken.None
        );
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    [RequiresDockerFact]
    public async Task TheReport_ReadsOnlyTheCallersShop()
    {
        var shopA = FakeCurrentUser.AShop();
        var shopB = FakeCurrentUser.AShop();
        await using (var db = fixture.CreateContext(shopA))
        {
            db.TrackedOrders.Add(Order(1, "Ankara", null));
            await db.SaveChangesAsync();
        }
        await using (var db = fixture.CreateContext(shopB))
        {
            db.TrackedOrders.Add(Order(1, "Van", null));
            await db.SaveChangesAsync();
        }

        var report = await ReportAsync(shopA);

        Assert.Equal(1, report.Current.Orders);
        Assert.Equal(["Ankara"], report.Cities.Select(c => c.City));
    }

    [RequiresDockerFact]
    public async Task TheReport_ProjectsLinesStagesAndTheCataloguesFiling()
    {
        var shop = FakeCurrentUser.AShop();
        await using (var db = fixture.CreateContext(shop))
        {
            var kolye = OrderProductKind.Create("Kolye", 1);
            db.OrderProductKinds.Add(kolye);
            db.ProductionStages.Add(ProductionStage.Create("Cila", 1, false, true));
            await db.SaveChangesAsync();
            var aile = OrderProductGroup.Create(kolye.Id, "Aile", 1);
            db.OrderProductGroups.Add(aile);
            await db.SaveChangesAsync();
            var product = OrderCatalogProduct.FromChannel("p-1");
            product.TakeChannel("Aile Kolyesi", null, 750m, null, true, []);
            product.Classify(kolye.Id, [aile.Id], CatalogFulfilment.Drawing);
            db.OrderCatalogProducts.Add(product);
            await db.SaveChangesAsync();
            db.TrackedOrders.Add(Order(1, "İzmir", product.Id, "Aile Kolyesi ( 3 harfli )"));
            await db.SaveChangesAsync();
        }

        var report = await ReportAsync(shop);

        Assert.Equal([new ReportShareDto("Kolye", 2)], report.Kinds);
        Assert.Equal([new ReportShareDto("Aile", 2)], report.Groups);
        Assert.Equal([new ReportShareDto("Drawing", 2)], report.Fulfilment);
        Assert.Equal([new ReportShareDto("GOLD", 2)], report.Plating);
        var sold = Assert.Single(report.Products);
        Assert.Equal("Aile Kolyesi", sold.Name);
        Assert.Equal(1500m, sold.Revenue);
        Assert.Equal(1500m, report.Current.Revenue);
        Assert.Equal(
            [new ReportStageDto(report.Now.Stages[0].StageId, "Cila", 0, null), new ReportStageDto(null, null, 2, null)],
            report.Now.Stages
        );
        Assert.Equal(new DateOnly(2026, 10, 26), report.To);
    }
}

/// <summary>The report's question: a preset, or two days no more than a report's reach apart.</summary>
public class GetOrderTrackingReportValidationTests
{
    private static readonly GetOrderTrackingReportQueryValidator Validator = new(new FakeLocalizer());

    private static readonly DateOnly May1 = new(2026, 5, 1);

    [Fact]
    public void APreset_IsAccepted() =>
        Validator.TestValidate(new GetOrderTrackingReportQuery(ReportPeriod.ThisMonth)).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void ACustomRange_IsAccepted() =>
        Validator
            .TestValidate(new GetOrderTrackingReportQuery(ReportPeriod.Custom, May1, May1.AddDays(399)))
            .ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void AnUnknownPeriod_IsRefused() =>
        Validator
            .TestValidate(new GetOrderTrackingReportQuery((ReportPeriod)99))
            .ShouldHaveValidationErrorFor(x => x.Period);

    [Fact]
    public void Custom_WithoutDates_IsRefused()
    {
        var result = Validator.TestValidate(new GetOrderTrackingReportQuery(ReportPeriod.Custom));

        result.ShouldHaveValidationErrorFor(x => x.From);
        result.ShouldHaveValidationErrorFor(x => x.To);
    }

    [Fact]
    public void Custom_FromAfterTo_IsRefused() =>
        Validator
            .TestValidate(new GetOrderTrackingReportQuery(ReportPeriod.Custom, May1, May1.AddDays(-1)))
            .ShouldHaveValidationErrorFor(x => x.To);

    [Fact]
    public void Custom_400Days_IsRefused() =>
        Validator
            .TestValidate(new GetOrderTrackingReportQuery(ReportPeriod.Custom, May1, May1.AddDays(400)))
            .ShouldHaveValidationErrorFor(x => x.To);

    [Fact]
    public void Preset_WithDates_IsRefused() =>
        Validator
            .TestValidate(new GetOrderTrackingReportQuery(ReportPeriod.ThisMonth, May1, May1))
            .ShouldHaveValidationErrorFor(x => x.From);
}
