using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Application.Reports.GetSoldItems;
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
/// What sold out of the drawer is a sale like any other: two çeyrek and five grams of gram altın are in
/// the day's revenue, has and piece count, and in every list the day is cut into.
/// </summary>
/// <remarks>
/// <para><b>The day this pins.</b> A shop sold one necklace and two çeyrek, and its landing page said
/// "1 adet, ₺6.076" over a drawer holding ₺28.462: the report counted barcoded pieces, and a coin has no
/// barcode. A sale is a goods line on a completed fiş — whatever the goods are.</para>
///
/// <para><b>And what is not a sale.</b> The lira a hurda alımı hands over is an item line too, and is
/// money; a cancelled fiş sold nothing. Both are in the fixture and in no figure.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class UnbarcodedSalesReportTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The day everything below was rung up — a Tuesday, inside Now's week and month.</summary>
    private static readonly DateTimeOffset SoldOn = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Two grams of 14K at 272 milyem: <c>(0,272 + 0,585) × 2,00 = 1,714</c>.</summary>
    private const decimal RingHas = 1.714m;
    private const decimal RingPrice = 12_000m;

    /// <summary>What the market settles one çeyrek at.</summary>
    private const decimal CeyrekHas = 1.605m;
    private const decimal CeyrekPrice = 11_000m;

    /// <summary>Five grams of 24K gram altın at 995 milyem.</summary>
    private const decimal BarHas = 4.975m;
    private const decimal BarPrice = 35_000m;

    /// <summary>A hundred grams of 999 silver.</summary>
    private const decimal SilverBarHas = 99.900m;
    private const decimal SilverBarPrice = 6_000m;

    /// <summary>The ring, two çeyrek, the gram altın, the silver bar — and the çeyrek sold for dollars.</summary>
    private const int Pieces = 1 + 2 + 1 + 1 + 1;

    private const decimal GoldHas = RingHas + (2 * CeyrekHas) + BarHas + CeyrekHas;

    /// <summary>Everything rung up in lira. The dollar çeyrek is counted, and is in no lira total.</summary>
    private const decimal RevenueInLira = RingPrice + (2 * CeyrekPrice) + BarPrice + SilverBarPrice;

    private static SaleDocument Fis(
        int storeId,
        int vaultId,
        string no,
        SaleKind kind,
        IReadOnlyCollection<SaleDocumentItem> items,
        DisplayCurrency currency = DisplayCurrency.TRY,
        IReadOnlyCollection<SaleDocumentTender>? tenders = null
    )
    {
        var fis = SaleDocument.Complete(
            no,
            storeId,
            vaultId,
            counterpartyId: null,
            currency,
            kind,
            items,
            tenders ?? [FisLines.Taken(items.Sum(i => i.LineTotal))],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, kind == SaleKind.Silver ? 60m : null, 0m),
            new SaleDocumentContext(SoldOn, null, "Ayşe"),
            IdentificationStamps.Small
        );

        fis.TenantId = Tenant;
        return fis;
    }

    private static SaleDocumentItem Coins(int coinId, decimal count, decimal unitPrice) =>
        SaleDocumentItem.ForValuable(
            ValuableRef.Coin(coinId),
            LinePricing.Of(PriceBasis.PerUnit, count, unitPrice),
            pureGoldGrams: count * CeyrekHas,
            fineValue: count * CeyrekHas
        );

    private async Task<SalesReportDto> ReadAsync(GetSalesReportQuery? query = null)
    {
        await using (var db = fixture.CreateContext())
        {
            // Each test owns the tables it reads — parent-last, as its neighbours on this server do.
            await db.SaleDocuments.ExecuteDeleteAsync();
            await db.Products.ExecuteDeleteAsync();
            await db.VaultBalances.ExecuteDeleteAsync();
            await db.VaultMovements.ExecuteDeleteAsync();
            await db.VaultTransactions.ExecuteDeleteAsync();
            await db.Vaults.ExecuteDeleteAsync();
            await db.Categories.ExecuteDeleteAsync();
            await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Stores.ExecuteDeleteAsync();

            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }

            var store = new Store { TenantId = Tenant, Name = "Avcılar" };
            var rings = new Category { Code = "YUZ", Name = "Yüzük" };
            db.Stores.Add(store);
            db.Categories.Add(rings);
            await db.SaveChangesAsync();

            var vault = Vault.OpenDrawer("Kasa", store.Id);
            vault.TenantId = Tenant;
            db.Vaults.Add(vault);

            // The catalog is global and outlives a test, so the coin is found before it is made.
            var ceyrek = await db.GoldCoins.FirstOrDefaultAsync(c => c.Code == "CEYREK");

            if (ceyrek is null)
            {
                ceyrek = new GoldCoin
                {
                    Code = "CEYREK",
                    GramWeight = 1.7540m,
                    Fineness = 0.916m,
                    PureGoldGrams = CeyrekHas,
                    DisplayOrder = 1,
                };
                db.GoldCoins.Add(ceyrek);
            }

            var ring = new Product
            {
                TenantId = Tenant,
                StoreId = store.Id,
                CategoryId = rings.Id,
                Code = "YUZ-0001",
                Created = SoldOn.AddDays(-30),
                PricingMode = PricingMode.GramBased,
                MetalType = MetalType.Gold,
                Purity = Karat.Karat14,
                GrossWeight = 2.00m,
                NetWeight = 2.00m,
                Workmanship = 0.272m,
            };

            db.Products.Add(ring);
            await db.SaveChangesAsync();

            // What completing the fiş below does to the card, written the way the till writes it.
            ring.MarkSold(RingPrice, DisplayCurrency.TRY, SoldOn, null, "Ayşe");

            // A çeyrek rung up and taken back: the fiş is cancelled, so it sold nothing.
            var cancelled = Fis(store.Id, vault.Id, "2026-00004", SaleKind.Gold, [Coins(ceyrek.Id, 1m, CeyrekPrice)]);
            cancelled.Cancel(SoldOn, null, "Ayşe");

            db.SaleDocuments.AddRange(
                // One basket: a ring off the shelf and two çeyrek out of the drawer, on one line.
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00001",
                    SaleKind.Gold,
                    [SaleDocumentItem.ForProduct(ring, RingPrice, 1.170m, RingHas), Coins(ceyrek.Id, 2m, CeyrekPrice)]
                ),
                // Gram altın by weight: five grams are one sale, not five.
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00002",
                    SaleKind.Gold,
                    [
                        SaleDocumentItem.ForValuable(
                            ValuableRef.Gold(Karat.Karat24),
                            LinePricing.Of(PriceBasis.PerUnit, 5m, 7_000m),
                            pureGoldGrams: BarHas,
                            fineValue: BarHas
                        ),
                    ]
                ),
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00003",
                    SaleKind.Silver,
                    [
                        SaleDocumentItem.ForValuable(
                            ValuableRef.SilverBar(Karat.Silver999),
                            LinePricing.Of(PriceBasis.PerUnit, 100m, 60m),
                            pureGoldGrams: 0m,
                            fineValue: SilverBarHas
                        ),
                    ]
                ),
                cancelled,
                // A hurda alımı: the drawer hands over lira and takes scrap. The lira is an item line and
                // is money — the shop sold nothing.
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00005",
                    SaleKind.Gold,
                    [FisLines.Given(60_000m)],
                    tenders: [FisLines.Taken(60_000m, pureGoldGrams: 9.160m)]
                ),
                // Rung up while the shop priced in dollars.
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00006",
                    SaleKind.Gold,
                    [Coins(ceyrek.Id, 1m, 300m)],
                    currency: DisplayCurrency.USD
                )
            );

            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();
        var handler = new GetSalesReportQueryHandler(
            context,
            new FakeCurrentUser(),
            SeededGoldCoinCatalog.Over(context),
            new FixedTimeProvider(Now)
        );

        return (await handler.Handle(query ?? new GetSalesReportQuery(), CancellationToken.None)).Value;
    }

    [RequiresDockerFact]
    public async Task WhatSoldOutOfTheDrawer_IsInTheDaysRevenueHasAndPieceCount()
    {
        var report = await ReadAsync();

        var day = Assert.Single(report.Daily);

        Assert.Equal(DateOnly.FromDateTime(SoldOn.UtcDateTime), day.Date);
        Assert.Equal(Pieces, day.SaleCount);
        Assert.Equal(GoldHas, day.FineValueGoldGrams);
        Assert.Equal(SilverBarHas, day.FineValueSilverGrams);
        Assert.Equal(RevenueInLira, day.Revenue);
    }

    [RequiresDockerFact]
    public async Task ACoinIsCountedByThePiece_AndWeighedMetalByTheSale()
    {
        var report = await ReadAsync();

        // Two çeyrek on one line are two pieces; five grams of gram altın are one sale. Six in all with
        // the ring, the silver bar and the dollar çeyrek — and not the cancelled one, nor the lira a
        // hurda alımı handed over.
        Assert.Equal(Pieces, report.TotalSaleCount);
        Assert.Equal(Pieces, Assert.Single(report.Monthly, m => m.SaleCount > 0).SaleCount);
    }

    [RequiresDockerFact]
    public async Task ASaleInAnotherCurrency_IsCountedAndNeverAddedToTheLira()
    {
        var report = await ReadAsync();

        Assert.Equal(1, report.Daily.Sum(d => d.OtherCurrencySaleCount));
        Assert.Equal(RevenueInLira, Assert.Single(report.Monthly, m => m.SaleCount > 0).Revenue);
    }

    [RequiresDockerFact]
    public async Task EveryPeriodList_HoldsTheSameSales()
    {
        var report = await ReadAsync();
        var breakdown = report.PeriodBreakdown;

        foreach (var rows in new[] { breakdown.ByCategory, breakdown.ByPurity, breakdown.BySeller, breakdown.ByStore })
        {
            Assert.Equal(Pieces, rows.Sum(r => r.Week.SaleCount));
            Assert.Equal(GoldHas, rows.Sum(r => r.Week.FineValueGoldGrams));
            Assert.Equal(SilverBarHas, rows.Sum(r => r.Week.FineValueSilverGrams));
            Assert.Equal(RevenueInLira, rows.Sum(r => r.Week.Revenue));
        }

        Assert.Equal("Ayşe", Assert.Single(breakdown.BySeller).Label);
        Assert.Equal("Avcılar", Assert.Single(breakdown.ByStore).Label);
    }

    [RequiresDockerFact]
    public async Task AValuableIsARowOfItsOwn_BesideTheCategories()
    {
        var report = await ReadAsync();

        foreach (var rows in new[] { Named(report.PeriodBreakdown.ByCategory), Named(report.ByCategory) })
        {
            // The ring under its category; the çeyrek under its own code, all three of them — two on the
            // lira fiş and one on the dollar one; gram altın and the silver bar under their kind alone.
            Assert.Equal(
                [
                    (null, "YUZ", 1),
                    (ValuableKind.GoldCoin, "CEYREK", 3),
                    (ValuableKind.Gold, string.Empty, 1),
                    (ValuableKind.SilverBar, string.Empty, 1),
                ],
                rows
            );
        }

        // A category row has an id and a valuable row has none: nothing in stock can be set beside it.
        Assert.All(report.ByCategory, row => Assert.Equal(row.Valuable is null, row.Id is not null));
    }

    /// <summary>A goods list as (valuable, label, pieces), in a stable order — the lists rank themselves.</summary>
    private static List<(ValuableKind? Valuable, string Label, int Pieces)> Named(
        IEnumerable<PeriodBreakdownRowDto> rows
    ) => [.. rows.Select(r => (r.Valuable, r.Label, r.Week.SaleCount)).OrderBy(r => r.Valuable).ThenBy(r => r.Label)];

    /// <inheritdoc cref="Named(IEnumerable{PeriodBreakdownRowDto})"/>
    private static List<(ValuableKind? Valuable, string Label, int Pieces)> Named(IEnumerable<SalesSeriesDto> rows) =>
        [.. rows.Select(r => (r.Valuable, r.Label, r.TotalSaleCount)).OrderBy(r => r.Valuable).ThenBy(r => r.Label)];

    [RequiresDockerFact]
    public async Task ACoinIsListedUnderItsCatalogHallmark_NotAmongThePiecesWithNoAyar()
    {
        var report = await ReadAsync();

        foreach (
            var rows in new[]
            {
                report.PeriodBreakdown.ByPurity.Select(r => (r.Id, Pieces: r.Week.SaleCount)),
                report.ByPurity.Select(r => (r.Id, Pieces: r.TotalSaleCount)),
            }
        )
        {
            // A çeyrek's line carries no karat — the coin is its own identity — and its catalog row says
            // 0,916: 22 ayar, where a jeweler looks for it.
            Assert.Equal(
                [((int)Karat.Karat14, 1), ((int)Karat.Karat22, 3), ((int)Karat.Karat24, 1), ((int)Karat.Silver999, 1)],
                rows.OrderBy(r => r.Id)
            );
        }
    }

    [RequiresDockerFact]
    public async Task WhatStockIsSetBeside_IsWhatLeftTheShelf()
    {
        var report = await ReadAsync();

        // Six pieces sold and one of them came off the shelf. Everything a reader compares with the
        // case — a row's share of sales against its share of stock, the day's sales against its intake —
        // reads the shelf figure, or five pieces that were never stock would make the case look emptied.
        var day = Assert.Single(report.Daily);
        Assert.Equal(1, day.ShelfSaleCount);
        Assert.Equal(RingHas, day.ShelfFineValueGoldGrams);
        Assert.Equal(0m, day.ShelfFineValueSilverGrams);

        foreach (var rows in new[] { report.ByCategory, report.ByPurity, report.BySeller, report.ByStore })
        {
            Assert.Equal(Pieces, rows.Sum(r => r.TotalSaleCount));
            Assert.Equal(1, rows.Sum(r => r.ShelfSaleCount));
            Assert.Equal(RingHas, rows.Sum(r => r.ShelfFineValueGoldGrams));
        }
    }

    [RequiresDockerFact]
    public async Task ShelfLife_IsAveragedOverTheShelfPiecesAlone()
    {
        var report = await ReadAsync();

        // The ring stood thirty days. Five valuables sold beside it stood on no shelf at all — divided
        // in, they would report it as having sold in five.
        Assert.Equal(30d, report.AverageDaysToSell);
        Assert.Equal(30d, Assert.Single(report.BySeller).AverageDaysToSell);
        Assert.Null(Assert.Single(report.ByCategory, c => c.Valuable == ValuableKind.GoldCoin).AverageDaysToSell);
    }

    /// <summary>The list under the figures, over the same fixture.</summary>
    private async Task<PaginatedList<SoldItemDto>> ListAsync(GetSoldItemsQuery? query = null)
    {
        await ReadAsync();

        await using var context = fixture.CreateContext();
        var handler = new GetSoldItemsQueryHandler(
            context,
            SeededGoldCoinCatalog.Over(context),
            new FixedTimeProvider(Now)
        );
        var day = DateOnly.FromDateTime(SoldOn.UtcDateTime);

        return (
            await handler.Handle(query ?? new GetSoldItemsQuery { From = day, To = day }, CancellationToken.None)
        ).Value;
    }

    [RequiresDockerFact]
    public async Task TheList_NamesTheSameSalesTheFiguresCount()
    {
        var list = await ListAsync();

        // Five lines for six pieces: the two çeyrek are one line. Not the cancelled fiş's coin, and not
        // the lira a hurda alımı handed over.
        Assert.Equal(5, list.TotalCount);
        Assert.Equal(Pieces, list.Items.Sum(i => i.Pieces));
        Assert.DoesNotContain(list.Items, i => i.DocumentNo is "2026-00004" or "2026-00005");

        var ring = Assert.Single(list.Items, i => i.ProductId is not null);
        Assert.Equal("YUZ-0001", ring.ProductCode);
        Assert.Equal("YUZ", ring.CategoryCode);
        Assert.Null(ring.Valuable);
        Assert.Equal(Karat.Karat14, ring.Purity);
        Assert.Equal(2.00m, ring.Weight);
        Assert.Equal(RingPrice, ring.LineTotal);
        Assert.Equal("2026-00001", ring.DocumentNo);
        Assert.Equal("Ayşe", ring.SellerName);
        Assert.Equal("Avcılar", ring.StoreName);

        // The coin: named by its code, hallmarked by its catalog row, counted and not weighed.
        var coins = Assert.Single(
            list.Items,
            i => i is { Valuable: ValuableKind.GoldCoin, Currency: DisplayCurrency.TRY }
        );
        Assert.Equal("CEYREK", coins.CoinCode);
        Assert.Equal(Karat.Karat22, coins.Purity);
        Assert.Equal(2, coins.Pieces);
        Assert.Null(coins.Weight);
        Assert.Equal(2 * CeyrekPrice, coins.LineTotal);
        Assert.Null(coins.CategoryId);

        // Weighed metal: its grams are its weight, and it is one piece.
        var bar = Assert.Single(list.Items, i => i.Valuable == ValuableKind.Gold);
        Assert.Equal(5m, bar.Weight);
        Assert.Equal(1, bar.Pieces);
        Assert.Equal(Karat.Karat24, bar.Purity);

        // A fiş in another currency is listed in its own money, never converted.
        var dollars = Assert.Single(list.Items, i => i.Currency == DisplayCurrency.USD);
        Assert.Equal(300m, dollars.LineTotal);
    }

    [RequiresDockerFact]
    public async Task TheList_IsCutOnTheDaysAskedFor_AndSortsAsAsked()
    {
        var dayBefore = DateOnly.FromDateTime(SoldOn.UtcDateTime).AddDays(-1);

        Assert.Empty((await ListAsync(new GetSoldItemsQuery { From = dayBefore, To = dayBefore })).Items);

        var soldOn = dayBefore.AddDays(1);
        var dearestFirst = await ListAsync(
            new GetSoldItemsQuery
            {
                From = soldOn,
                To = soldOn,
                OrderBy = "lineTotal desc",
                PageSize = 2,
            }
        );

        // Paged and sorted on the server: the two dearest lines of five.
        Assert.Equal(5, dearestFirst.TotalCount);
        Assert.Equal([BarPrice, 2 * CeyrekPrice], dearestFirst.Items.Select(i => i.LineTotal));
    }

    [RequiresDockerFact]
    public async Task ReadAsOfADay_ADrawerSaleAfterItIsNotInTheReport()
    {
        var report = await ReadAsync(new GetSalesReportQuery(AsOf: new DateOnly(2026, 9, 14)));

        Assert.Equal(0, report.TotalSaleCount);
        Assert.Empty(report.Daily);
        Assert.Empty(report.PeriodBreakdown.ByCategory);
    }
}
