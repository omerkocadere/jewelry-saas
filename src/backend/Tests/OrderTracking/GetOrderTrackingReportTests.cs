using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Reports;
using KuyumSmart.Application.OrderTracking.Reports.GetOrderTrackingReport;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>The owner's report read from a real database: one tenant's orders, their pieces and the catalogue's filing.</summary>
[Collection(SqlServerCollection.Name)]
public class GetOrderTrackingReportTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(
        int number,
        string city,
        int? productId,
        string name = "Harf Kolye",
        LineChoice[]? choices = null
    ) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddHours(-number),
                new OrderCustomer("Naz Çalışkan", "05321112233", city, "Merkez", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [
                    new OrderLineDraft(
                        productId,
                        null,
                        name,
                        null,
                        2,
                        750m,
                        new LineAttributes(Choices: choices ?? [new(LineField.Plating, null, "GOLD")])
                    ),
                ],
                1,
                Now
            )
            .Value;

    private async Task<OrderTrackingReportDto> ReportAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        var result = await new GetOrderTrackingReportQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetOrderTrackingReportQuery(ReportPeriod.Last30Days),
            CancellationToken.None
        );
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    [RequiresDockerFact]
    public async Task TheReport_ReadsOnlyTheCallersTenant()
    {
        var tenantA = FakeCurrentUser.ATenant();
        var tenantB = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenantA))
        {
            db.TrackedOrders.Add(Order(1, "Ankara", null));
            await db.SaveChangesAsync();
        }
        await using (var db = fixture.CreateContext(tenantB))
        {
            db.TrackedOrders.Add(Order(1, "Van", null));
            await db.SaveChangesAsync();
        }

        var report = await ReportAsync(tenantA);

        Assert.Equal(1, report.Current.Orders);
        Assert.Equal(["Ankara"], report.Cities.Select(c => c.City));
    }

    [RequiresDockerFact]
    public async Task TheReport_ProjectsLinesStagesAndTheCataloguesFiling()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            var kolye = OrderProductKind.Create("Kolye", 1);
            db.OrderProductKinds.Add(kolye);
            db.ProductionStages.Add(ProductionStage.Create("Cila", 1, StageColor.Orange));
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

        var report = await ReportAsync(tenant);

        Assert.Equal([new ReportShareDto("Kolye", 2)], report.Kinds);
        Assert.Equal([new ReportShareDto("Aile", 2)], report.Groups);
        Assert.Equal([new ReportShareDto("Drawing", 2)], report.Fulfilment);
        Assert.Equal([new ReportShareDto("GOLD", 2)], report.Plating);
        var sold = Assert.Single(report.Products);
        Assert.Equal("Aile Kolyesi", sold.Name);
        Assert.Equal(1500m, sold.Revenue);
        Assert.Equal(1500m, report.Current.Revenue);
        Assert.Equal(
            [
                new ReportStageDto(report.Now.Stages[0].StageId, "Cila", 0, null),
                new ReportStageDto(null, null, 2, null),
            ],
            report.Now.Stages
        );
        Assert.Equal(new DateOnly(2026, 10, 26), report.To);
    }

    /// <summary>A piece whose stage was deleted is over with it: the report counts it on no row, "aşamasız" included.</summary>
    [RequiresDockerFact]
    public async Task TheReport_ReadsAPieceOnADeletedStage_AsOnNoRow()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            db.ProductionStages.Add(ProductionStage.Create("Cila", 1, StageColor.Orange));
            var order = Order(1, "İzmir", null);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            await db.OnDeletedStageAsync(order.Lines.Single().Id, "03/11 PUNTA");
        }

        var report = await ReportAsync(tenant);

        // The report ran against the seeded stage: its row is there, with no piece on it.
        Assert.Contains(report.Now.Stages, s => s is { Name: "Cila", Pieces: 0 });
        // Fails if: the query stops projecting l.RetiredStageName != null into ReportLine.OnDeletedStage.
        Assert.DoesNotContain(report.Now.Stages, s => s.StageId is null);
    }

    /// <summary>
    /// A necklace plated in two colours counts under both, one with no plating under the "not written" row, and a
    /// choice of another column is no plating.
    /// </summary>
    [RequiresDockerFact]
    public async Task APieceWithTwoPlatings_CountsUnderBoth_AndOneWithNone_UnderTheUnset()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.AddRange(
                Order(
                    1,
                    "Ankara",
                    null,
                    choices:
                    [
                        new(LineField.Plating, "Kaplama Rengi", "GOLD"),
                        new(LineField.Size, "Zincir Uzunluğu", "60 cm"),
                        new(LineField.Plating, "Zincir Kaplaması", "ROSE"),
                    ]
                ),
                Order(2, "Van", null, choices: [new(LineField.Size, "Zincir Uzunluğu", "50 cm")])
            );
            await db.SaveChangesAsync();
        }

        var report = await ReportAsync(tenant);

        Assert.Equal(
            [new ReportShareDto("GOLD", 2), new ReportShareDto("ROSE", 2), new ReportShareDto(null, 2)],
            report.Plating
        );
    }
}

/// <summary>The report's question: a preset, or two days no more than a report's reach apart.</summary>
public class GetOrderTrackingReportValidationTests
{
    private static readonly GetOrderTrackingReportQueryValidator Validator = new(new FakeLocalizer());

    private static readonly DateOnly May1 = new(2026, 5, 1);

    [Fact]
    public void APreset_IsAccepted() =>
        Validator
            .TestValidate(new GetOrderTrackingReportQuery(ReportPeriod.ThisMonth))
            .ShouldNotHaveAnyValidationErrors();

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
