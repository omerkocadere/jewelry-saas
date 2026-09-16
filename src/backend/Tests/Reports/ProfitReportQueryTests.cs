using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetProfitReport;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// The profit report sums işlem kârı per unit — and never across units.
/// </summary>
/// <remarks>
/// <para><b>Against a real server, because the whole report is grouped SQL</b> over the documents and
/// their owned profit rows: a count per slice, and a sum per slice and unit. Two failures are cheap to
/// write and invisible on a screen with one kind of fiş — an uncomputed document dropping out of the
/// count because it has no rows to join, and a document earning in two units being counted twice.</para>
///
/// <para>Fişler are built through <see cref="SaleDocument.Complete"/> from real legs, on the shop
/// owner's own board: has altın 7.000 ₺, 14K counted at 570, has gümüş 60 ₺, € at 45 ₺.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class ProfitReportQueryTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateOnly Monday = new(2026, 9, 14);
    private static readonly DateOnly Tuesday = new(2026, 9, 15);

    private static readonly DateTimeOffset ReadAt = new(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);

    private static ValuationBoard Board(bool goldQuoted = true) =>
        new()
        {
            GoldRates = goldQuoted
                ? new Dictionary<DisplayCurrency, FineRate>
                {
                    [DisplayCurrency.TRY] = new(7_000m, PureGoldRateSource.Feed, ReadAt),
                }
                : new Dictionary<DisplayCurrency, FineRate>(),
            SilverRates = new Dictionary<DisplayCurrency, FineRate>
            {
                [DisplayCurrency.TRY] = new(60m, PureGoldRateSource.Feed, ReadAt),
            },
            ScrapPureFineness = new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.570m },
            CoinPureGold = new Dictionary<int, decimal>(),
        };

    private sealed record Shop(int StoreId, int VaultId, Product Watch, Product Strap);

    /// <summary>
    /// A hurda bought: 2,60 gr of 14K in (1,482 has) for <paramref name="paid"/> lira counted out.
    /// </summary>
    private static SaleDocument ScrapPurchase(
        Shop shop,
        string no,
        DateOnly day,
        string seller,
        decimal paid,
        bool goldQuoted = true
    )
    {
        var gold = new FineSettlement(FineMetal.Gold, Board(goldQuoted));
        var cash = ValuableRef.Cash(SettlementUnit.TRY);

        return Close(
            shop,
            no,
            day,
            seller,
            SaleKind.Gold,
            gold,
            [SaleDocumentItem.ForValuable(cash, LinePricing.Of(PriceBasis.PerUnit, paid, 1m), 0m, gold.Of(cash, paid))],
            [
                SaleDocumentTender.Take(
                    TenderKind.ScrapGold,
                    ValuableRef.ScrapGold(Karat.Karat14),
                    LinePricing.Of(PriceBasis.Lot, 2.60m, paid),
                    PureMetal.GoldGrams(Karat.Karat14, 2.60m),
                    gold
                ),
            ]
        );
    }

    /// <summary>50 gr of 999 silver bar in (49,950 has gümüş) for ₺2.697 out (44,950): +5,000.</summary>
    private static SaleDocument SilverPurchase(Shop shop, string no, DateOnly day, string seller)
    {
        var silver = new FineSettlement(FineMetal.Silver, Board());
        var cash = ValuableRef.Cash(SettlementUnit.TRY);

        return Close(
            shop,
            no,
            day,
            seller,
            SaleKind.Silver,
            silver,
            [SaleDocumentItem.ForValuable(cash, LinePricing.Of(PriceBasis.PerUnit, 2_697m, 1m), 0m, silver.Of(cash, 2_697m))],
            [
                SaleDocumentTender.Take(
                    TenderKind.SilverBar,
                    ValuableRef.SilverBar(Karat.Silver999),
                    LinePricing.Of(PriceBasis.Lot, 50m, 2_697m),
                    0m,
                    silver
                ),
            ]
        );
    }

    /// <summary>
    /// A watch bought for 100 € and sold for ₺9.000 at 45 (+100 €), and a strap bought for ₺500 and
    /// sold for ₺800 (+₺300) — one fiş earning in two currencies.
    /// </summary>
    private static SaleDocument WatchSale(Shop shop, string no, DateOnly day, string seller)
    {
        var none = new FineSettlement(null, Board());

        return Close(
            shop,
            no,
            day,
            seller,
            SaleKind.FixedCost,
            none,
            [
                SaleDocumentItem.ForFixedCostProduct(
                    shop.Watch,
                    9_000m,
                    DisplayCurrency.TRY,
                    new Dictionary<DisplayCurrency, decimal?> { [DisplayCurrency.TRY] = 1m / 45m }
                ),
                SaleDocumentItem.ForFixedCostProduct(
                    shop.Strap,
                    800m,
                    DisplayCurrency.TRY,
                    new Dictionary<DisplayCurrency, decimal?>()
                ),
            ],
            [
                SaleDocumentTender.Take(
                    TenderKind.Cash,
                    ValuableRef.Cash(SettlementUnit.TRY),
                    LinePricing.Of(PriceBasis.PerUnit, 9_800m, 1m),
                    0m,
                    none
                ),
            ]
        );
    }

    private static SaleDocument Close(
        Shop shop,
        string no,
        DateOnly day,
        string seller,
        SaleKind kind,
        FineSettlement settlement,
        SaleDocumentItem[] items,
        SaleDocumentTender[] tenders
    )
    {
        var fis = SaleDocument.Complete(
            no,
            shop.StoreId,
            shop.VaultId,
            customerId: null,
            DisplayCurrency.TRY,
            kind,
            items,
            tenders,
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(
                settlement.Board.RateFor(FineMetal.Gold, DisplayCurrency.TRY)?.Price,
                settlement.Board.RateFor(FineMetal.Gold, DisplayCurrency.TRY)?.Source,
                kind == SaleKind.Silver ? settlement.RateIn(DisplayCurrency.TRY)?.Price : null,
                settlement.OfResidual(SettlementUnit.TRY, 0m).Fine
            ),
            new SaleDocumentContext(new DateTimeOffset(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero), null, seller)
        );

        fis.TenantId = Tenant;
        return fis;
    }

    /// <summary>
    /// One shop and a Monday–Tuesday of fişler, then the report over both days.
    /// </summary>
    /// <remarks>
    /// Monday: Ayşe buys hurda for ₺10.000 (+0,053) and sells a watch and a strap on one fiş (+100 €,
    /// +₺300). Tuesday: Mehmet buys
    /// hurda for ₺10.234 (+0,020), buys a silver bar (+5,000 has gümüş), and buys hurda during a gold
    /// outage (uncomputed); a fourth fiş of his, +0,053, was cancelled.
    /// </remarks>
    private async Task<ProfitReportDto> ReportAsync()
    {
        await using (var db = fixture.CreateContext())
        {
            // Each test owns the tables it reads: a document left behind by a neighbour would be a
            // fiş this shop never wrote.
            await db.SaleDocuments.ExecuteDeleteAsync();
            await db.Products.ExecuteDeleteAsync();
            await db.Vaults.ExecuteDeleteAsync();
            await db.Categories.ExecuteDeleteAsync();
            await db.Stores.ExecuteDeleteAsync();

            // The tenant outlives the tables above it, and has to exist at all: `Stores` carries a
            // real foreign key to it.
            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }

            var store = new Store { TenantId = Tenant, Name = "Avcılar" };
            var category = new Category { Code = "SAT", Name = "Saat" };
            db.Stores.Add(store);
            db.Categories.Add(category);
            await db.SaveChangesAsync();

            var vault = Vault.OpenDrawer("Kasa", store.Id);
            vault.TenantId = Tenant;
            db.Vaults.Add(vault);

            var watch = new Product
            {
                TenantId = Tenant,
                StoreId = store.Id,
                CategoryId = category.Id,
                Code = "SAT-0001",
                PricingMode = PricingMode.FixedCost,
                FixedCostInfo = new FixedCostInfo(100m, DisplayCurrency.EUR),
            };
            var strap = new Product
            {
                TenantId = Tenant,
                StoreId = store.Id,
                CategoryId = category.Id,
                Code = "SAT-0002",
                PricingMode = PricingMode.FixedCost,
                FixedCostInfo = new FixedCostInfo(500m, DisplayCurrency.TRY),
            };
            db.Products.AddRange(watch, strap);
            await db.SaveChangesAsync();

            var shop = new Shop(store.Id, vault.Id, watch, strap);

            var cancelled = ScrapPurchase(shop, "2026-00006", Tuesday, "Mehmet", 10_000m);
            cancelled.Cancel(DateTimeOffset.UtcNow, null, "Mehmet");

            db.SaleDocuments.AddRange(
                ScrapPurchase(shop, "2026-00001", Monday, "Ayşe", 10_000m),
                WatchSale(shop, "2026-00002", Monday, "Ayşe"),
                ScrapPurchase(shop, "2026-00003", Tuesday, "Mehmet", 10_234m),
                SilverPurchase(shop, "2026-00004", Tuesday, "Mehmet"),
                ScrapPurchase(shop, "2026-00005", Tuesday, "Mehmet", 10_000m, goldQuoted: false),
                cancelled
            );
            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();

        var handler = new GetProfitReportQueryHandler(
            context,
            new FakeCurrentUser(),
            new FixedTimeProvider(new DateTimeOffset(2026, 9, 16, 12, 0, 0, TimeSpan.Zero))
        );

        var result = await handler.Handle(new GetProfitReportQuery(Monday, Tuesday), CancellationToken.None);

        return result.Value;
    }

    /// <summary>
    /// The period per unit: ₺300 and 100 € off Ayşe's one watch fiş, has altın off two hurda purchases
    /// (the third, rung up in an outage, earned nothing), has gümüş off one silver bar.
    /// </summary>
    private static readonly ProfitUnitTotalDto[] Everything =
    [
        new(SettlementUnit.TRY, 300.00m, 1),
        new(SettlementUnit.EUR, 100.00m, 1),
        new(SettlementUnit.PureGoldGram, 0.073m, 2),
        new(SettlementUnit.PureSilverGram, 5.000m, 1),
    ];

    [RequiresDockerFact]
    public async Task TheTotals_AreSummedPerUnit_AndNeverAcrossUnits()
    {
        var report = await ReportAsync();

        // ₺300; 100 €; 0,053 + 0,020 has altın; 5,000 has gümüş. Four rows, never one figure.
        Assert.Equal(Everything, report.Totals.Profits);
    }

    /// <summary>
    /// A fiş with two profit rows is one fiş: it counts once and feeds both sums.
    /// </summary>
    /// <remarks>
    /// The failure this pins is the tempting single query — documents joined to their profit rows and
    /// counted — which would call Monday three fişler and Ayşe three sales.
    /// </remarks>
    [RequiresDockerFact]
    public async Task AFisEarningInTwoCurrencies_CountsOnce_AndFeedsBothSums()
    {
        var report = await ReportAsync();

        var monday = report.Daily.Single(d => d.Day == Monday);
        Assert.Equal(2, monday.DocumentCount);
        Assert.Contains(new ProfitUnitTotalDto(SettlementUnit.TRY, 300.00m, 1), monday.Profits);
        Assert.Contains(new ProfitUnitTotalDto(SettlementUnit.EUR, 100.00m, 1), monday.Profits);

        var ayse = report.BySeller.Single(s => s.Label == "Ayşe");
        Assert.Equal(2, ayse.SaleCount);
        Assert.Equal(3, ayse.Profits.Count);
    }

    [RequiresDockerFact]
    public async Task AnUncomputedFis_IsCounted_AndContributesNothing()
    {
        var report = await ReportAsync();

        Assert.Equal(5, report.Totals.DocumentCount);
        Assert.Equal(1, report.Totals.UncomputedDocumentCount);
    }

    [RequiresDockerFact]
    public async Task ACancelledFis_IsNeitherCountedNorSummed()
    {
        var report = await ReportAsync();

        // Its +0,053 would have made the gold row 0,126, and the count six.
        Assert.Equal(0.073m, report.Totals.Profits.Single(p => p.Unit == SettlementUnit.PureGoldGram).Amount);
        Assert.Equal(5, report.Totals.DocumentCount);
    }

    [RequiresDockerFact]
    public async Task EachDay_CarriesItsOwnUnits()
    {
        var report = await ReportAsync();

        Assert.Equal(new[] { (Monday, 2), (Tuesday, 3) }, report.Daily.Select(d => (d.Day, d.DocumentCount)));

        Assert.Equal(
            new ProfitUnitTotalDto[]
            {
                new(SettlementUnit.TRY, 300.00m, 1),
                new(SettlementUnit.EUR, 100.00m, 1),
                new(SettlementUnit.PureGoldGram, 0.053m, 1),
            },
            report.Daily[0].Profits
        );
        Assert.Equal(
            new ProfitUnitTotalDto[]
            {
                new(SettlementUnit.PureGoldGram, 0.020m, 1),
                new(SettlementUnit.PureSilverGram, 5.000m, 1),
            },
            report.Daily[1].Profits
        );
    }

    [RequiresDockerFact]
    public async Task EachSeller_CarriesTheirOwnUnits_BusiestFirst()
    {
        var report = await ReportAsync();

        Assert.Equal(new[] { "Mehmet", "Ayşe" }, report.BySeller.Select(s => s.Label));
        Assert.Equal(new[] { 3, 2 }, report.BySeller.Select(s => s.SaleCount));

        Assert.Equal(
            new ProfitUnitTotalDto[]
            {
                new(SettlementUnit.PureGoldGram, 0.020m, 1),
                new(SettlementUnit.PureSilverGram, 5.000m, 1),
            },
            report.BySeller[0].Profits
        );
        Assert.Equal(
            new ProfitUnitTotalDto[]
            {
                new(SettlementUnit.TRY, 300.00m, 1),
                new(SettlementUnit.EUR, 100.00m, 1),
                new(SettlementUnit.PureGoldGram, 0.053m, 1),
            },
            report.BySeller[1].Profits
        );
    }

    /// <summary>
    /// A unit's count is the fişler that earned in that unit, never every fiş of the row.
    /// </summary>
    /// <remarks>
    /// Mehmet wrote three fişler: a hurda that earned has altın, a silver bar that earned has gümüş and
    /// a hurda rung up in an outage that earned nothing. His gold figure comes from one of them, and a
    /// ranking that printed "3 fiş" beside it would say otherwise.
    /// </remarks>
    [RequiresDockerFact]
    public async Task EachUnitRow_CountsOnlyTheFislerThatEarnedInIt()
    {
        var report = await ReportAsync();

        var mehmet = report.BySeller.Single(s => s.Label == "Mehmet");
        Assert.Equal(3, mehmet.SaleCount);
        Assert.Equal(1, mehmet.Profits.Single(p => p.Unit == SettlementUnit.PureGoldGram).DocumentCount);
        Assert.Equal(1, mehmet.Profits.Single(p => p.Unit == SettlementUnit.PureSilverGram).DocumentCount);

        Assert.Equal(2, report.Totals.Profits.Single(p => p.Unit == SettlementUnit.PureGoldGram).DocumentCount);
        Assert.Equal(5, report.ByStore.Single().SaleCount);
    }

    [RequiresDockerFact]
    public async Task TheStoreRow_AddsUpToTheTotals()
    {
        var report = await ReportAsync();

        var store = Assert.Single(report.ByStore);
        Assert.Equal(5, store.SaleCount);
        Assert.Equal(Everything, store.Profits);
    }
}
