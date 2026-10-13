using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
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
/// The sales report counts a sold piece at the has its fiş sealed, counts what a completed fiş sold and
/// nothing else, and says so about the lines nothing could value.
/// </summary>
/// <remarks>
/// <para><b>Against a real server, because the figure is a seal read in SQL.</b> The report reads each
/// goods line of each completed fiş — which has to keep a line with no seal, never count a cancelled
/// document's leg, and never be swayed by what a product card says. None of that is visible
/// client-side, and <c>SalesProjectionTests</c> only reads the SQL rather than running it.</para>
///
/// <para><b>The fixture is built so that reading the card instead would fail.</b> The ring's card now
/// says 2,170 g and its sale sealed 1,714: somebody edited the işçilik afterwards, which is exactly
/// what must not restate a closed sale. One shop, six sales, and each one is a case — two sealed on a
/// gold fiş, one on a silver one, one whose fiş was cancelled and was then rung up again at a different
/// işçilik, a watch that carries no has by its nature, and a card nobody finished. And a seventh piece
/// that is no sale at all: a card carrying a sale stamp with no fiş behind it.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SalesReportQueryTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The day every sale below was rung up — one calendar day, so the daily series has one row.</summary>
    private static readonly DateTimeOffset SoldOn = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>What the ring's sale sealed: 2,00 g of 14K at the 272 milyem it carried that day.</summary>
    private const decimal RingSealed = 1.714m;

    /// <summary>What the ring's card says now, after somebody raised its işçilik to 500 milyem.</summary>
    private const decimal RingCardToday = 2.170m;

    /// <summary>Ten grams of 22K at 150 milyem: <c>(0,150 + 0,916) × 10,00 = 10,660</c>.</summary>
    private const decimal BraceletSealed = 10.660m;

    /// <summary>Forty grams of 925 at 120 milyem: <c>(0,120 + 0,925) × 40,00 = 41,800</c> has gümüş.</summary>
    private const decimal ChainSealed = 41.800m;

    /// <summary>
    /// Three grams of 14K at 272 milyem: <c>(0,272 + 0,585) × 3,00 = 2,571</c>. Stamped on a card no fiş
    /// ever sold, so it must appear in no figure.
    /// </summary>
    private const decimal StampedOnTheCard = 2.571m;

    /// <summary>
    /// Two grams of 14K at 400 milyem: <c>(0,400 + 0,585) × 2,00 = 1,970</c> — the second sale of the
    /// piece whose first fiş was cancelled, at the işçilik its card carried by then.
    /// </summary>
    private const decimal RerungSealed = 1.970m;

    /// <summary>Every gram of has altın the six sales sealed.</summary>
    private const decimal GoldSealed = RingSealed + BraceletSealed + RerungSealed;

    /// <summary>The ring, the bracelet, the chain, the piece rung up twice, the unfinished card and the watch.</summary>
    private const int Sales = 6;

    /// <summary>What every piece but the watch was rung up for, in lira.</summary>
    private const decimal PieceSoldFor = 12_000m;

    /// <summary>What the watch was rung up for — in dollars, while the shop priced in them.</summary>
    private const decimal WatchPriceUsd = 500m;

    /// <summary>Five sales in lira. The watch is the sixth, and is in no lira total.</summary>
    private const decimal RevenueInLira = 5 * PieceSoldFor;

    private sealed record Sold(SalesReportDto Report, IReadOnlyList<Product> Pieces);

    private static Product Card(
        int storeId,
        int categoryId,
        string code,
        MetalType? metal,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship,
        PricingMode mode = PricingMode.GramBased,
        FixedCostInfo? fixedCost = null
    ) =>
        new()
        {
            TenantId = Tenant,
            StoreId = storeId,
            CategoryId = categoryId,
            Code = code,
            Created = Now.AddDays(-30),
            PricingMode = mode,
            MetalType = metal,
            Purity = purity,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
            FixedCostInfo = fixedCost,
        };

    private static SaleDocument Fis(
        int storeId,
        int vaultId,
        string no,
        SaleKind kind,
        IReadOnlyCollection<SaleDocumentItem> items,
        DisplayCurrency currency = DisplayCurrency.TRY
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
            // Settled in cash to the lira, so the document needs no customer. What it was paid with is
            // beside the point here: the report reads the has a sale sealed, never the tenders.
            [FisLines.Taken(items.Sum(i => i.LineTotal))],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, kind == SaleKind.Silver ? 60m : null, 0m),
            new SaleDocumentContext(SoldOn, null, "Ayşe"),
            IdentificationStamps.Small
        );

        fis.TenantId = Tenant;
        return fis;
    }

    /// <summary>What completing a fiş writes on the card beside the line — a copy, which the report never reads.</summary>
    private static void Sell(Product piece) => piece.MarkSold(PieceSoldFor, DisplayCurrency.TRY, SoldOn, null, "Ayşe");

    private async Task<Sold> ReadAsync(GetSalesReportQuery? query = null)
    {
        List<Product> pieces;

        await using (var db = fixture.CreateContext())
        {
            // Each test owns the tables it reads — parent-last, because a sold product is referenced by
            // the fiş line that sold it and a drawer by its branch.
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
            var watches = new Category { Code = "SAT", Name = "Saat" };
            db.Stores.Add(store);
            db.Categories.AddRange(rings, watches);
            await db.SaveChangesAsync();

            var vault = Vault.OpenDrawer("Kasa", store.Id);
            vault.TenantId = Tenant;
            db.Vaults.Add(vault);
            await db.SaveChangesAsync();

            var ring = Card(store.Id, rings.Id, "YUZ-0001", MetalType.Gold, Karat.Karat14, 2.00m, 0.272m);
            var bracelet = Card(store.Id, rings.Id, "YUZ-0002", MetalType.Gold, Karat.Karat22, 10.00m, 0.150m);
            var chain = Card(store.Id, rings.Id, "YUZ-0003", MetalType.Silver, Karat.Silver925, 40.00m, 0.120m);
            // A card carrying a sale stamp and no fiş. The stamp is the copy a fiş writes beside its
            // line for the product screens; by itself it is not a sale, and the report must not read it.
            var stamped = Card(store.Id, rings.Id, "YUZ-0004", MetalType.Gold, Karat.Karat14, 3.00m, 0.272m);
            // Sold on a fiş, that fiş cancelled, then sold again on another — at a different işçilik, so
            // the cancelled leg's figure and the standing sale's are two distinct numbers.
            var rerung = Card(store.Id, rings.Id, "YUZ-0005", MetalType.Gold, Karat.Karat14, 2.00m, 0.272m);
            // Nobody typed an işçilik, so nothing can value it: the line is sealed with no has.
            var unfinished = Card(store.Id, rings.Id, "YUZ-0006", MetalType.Gold, Karat.Karat14, 2.00m, null);
            var watch = Card(
                store.Id,
                watches.Id,
                "SAT-0001",
                null,
                null,
                null,
                null,
                mode: PricingMode.FixedCost,
                fixedCost: new FixedCostInfo(100m, DisplayCurrency.EUR)
            );

            pieces = [ring, bracelet, chain, stamped, rerung, unfinished, watch];
            db.Products.AddRange(pieces);
            await db.SaveChangesAsync();

            // Every card is stamped as the till stamps it. Only the fişler below make a sale of one.
            foreach (var piece in pieces)
                Sell(piece);

            db.SaleDocuments.AddRange(
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00001",
                    SaleKind.Gold,
                    [
                        SaleDocumentItem.ForProduct(ring, PieceSoldFor, 1.170m, RingSealed),
                        SaleDocumentItem.ForProduct(bracelet, PieceSoldFor, 9.160m, BraceletSealed),
                    ]
                ),
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00002",
                    SaleKind.Silver,
                    [SaleDocumentItem.ForProduct(chain, PieceSoldFor, 0m, ChainSealed)]
                ),
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00005",
                    SaleKind.Gold,
                    [SaleDocumentItem.ForProduct(unfinished, PieceSoldFor, 1.170m, fineValue: null)]
                ),
                // Rung up while the shop priced in dollars. One of the six sales in every count; what it
                // sold for is in no lira total.
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00006",
                    SaleKind.FixedCost,
                    [
                        SaleDocumentItem.ForFixedCostProduct(
                            watch,
                            WatchPriceUsd,
                            DisplayCurrency.USD,
                            new Dictionary<DisplayCurrency, decimal?>()
                        ),
                    ],
                    DisplayCurrency.USD
                )
            );

            // ── The cancelled fiş, and the second sale of the same piece ───────────
            var cancelled = Fis(
                store.Id,
                vault.Id,
                "2026-00003",
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(rerung, 11_000m, 1.170m, RingSealed)]
            );
            cancelled.Cancel(SoldOn, null, "Ayşe");
            db.SaleDocuments.Add(cancelled);

            // Cancelling hands the piece back; it is rung up again once its işçilik has been raised.
            rerung.ReturnToStock();
            rerung.Workmanship = 0.400m;
            Sell(rerung);
            db.SaleDocuments.Add(
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00004",
                    SaleKind.Gold,
                    [SaleDocumentItem.ForProduct(rerung, PieceSoldFor, 1.170m, RerungSealed)]
                )
            );

            // ── And the edit that must not restate the ring's closed sale ──────────
            ring.Workmanship = 0.500m;

            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();

        var handler = new GetSalesReportQueryHandler(
            context,
            new FakeCurrentUser(),
            SeededGoldCoinCatalog.Over(context),
            new FixedTimeProvider(Now)
        );
        var result = await handler.Handle(query ?? new GetSalesReportQuery(), CancellationToken.None);

        return new Sold(result.Value, pieces);
    }

    [RequiresDockerFact]
    public async Task TheHeadline_IsWhatTheSalesSealed_NotWhatTheCardsSayToday()
    {
        var (report, pieces) = await ReadAsync();

        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);

        // The assertion that would fail if the report recomputed from the product card: the ring's own
        // card now answers 2,170, and the report has to be deaf to it.
        var ringToday = ProductCost.PureGoldOf(pieces[0]);
        Assert.Equal(RingCardToday, ringToday);
        Assert.NotEqual(GoldSealed - RingSealed + RingCardToday, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task ACardsOwnSaleStamp_IsNotASale()
    {
        var (report, pieces) = await ReadAsync();

        // The fourth card says it was sold, for 12.000 lira and 2,571 g of has, and no fiş ever sold
        // it. A sale is a line on a completed fiş: the stamp is a copy for the product screens, and a
        // report that read it too would count every piece the till sells twice.
        Assert.NotNull(pieces[3].SoldAt);
        Assert.Equal(Sales, report.TotalSaleCount);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
        Assert.NotEqual(GoldSealed + StampedOnTheCard, report.TotalFineValueGoldGrams);
        Assert.Equal(RevenueInLira, Assert.Single(report.Daily).Revenue);
    }

    [RequiresDockerFact]
    public async Task ACancelledFissLeg_IsNeitherReadNorAddedToTheSaleThatReplacedIt()
    {
        var (report, _) = await ReadAsync();

        // Two figures exist for this piece: 1,714 on a cancelled document and 1,970 on the fiş that
        // actually stands. The standing line is read, the dead leg is nowhere, and the two are never
        // added.
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
        Assert.NotEqual(GoldSealed + RingSealed, report.TotalFineValueGoldGrams);
        Assert.NotEqual(GoldSealed - RerungSealed + RingSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task APieceSoldOnAFis_IsCountedOnce_ThoughItsCardHoldsTheFigureToo()
    {
        var (report, _) = await ReadAsync();

        // The ring's card and the ring's line both say 1,714 — completing a fiş writes both, at one
        // call. Six sales, not twelve, and the has counted once each.
        Assert.Equal(Sales, report.TotalSaleCount);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
        Assert.Equal(Sales, report.ByPurity.Sum(p => p.TotalSaleCount));
    }

    [RequiresDockerFact]
    public async Task SilverIsHasGumus_AndNeverJoinsTheGold()
    {
        var (report, _) = await ReadAsync();

        Assert.Equal(ChainSealed, report.TotalFineValueSilverGrams);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task OnlyACardNobodyFinished_IsCountedRatherThanValued()
    {
        var (report, _) = await ReadAsync();

        // Six pieces left the shop and exactly one has no has: the card with no işçilik on it. Every
        // other line of a metal fiş is sealed — which is what makes this count a to-do list rather than
        // a permanent shortfall.
        Assert.Equal(Sales, report.TotalSaleCount);
        Assert.Equal(1, report.UnvaluedSaleCount);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task AWatchIsNotAGap_BecauseItCarriesNoHasByItsNature()
    {
        var (report, _) = await ReadAsync();

        // The watch is one of the six sales and is not the unvalued one: a fixed-cost piece earns
        // money, and reporting it as a card somebody has to go and fix would be a false alarm on every
        // watch the shop ever sells.
        Assert.Equal(1, report.UnvaluedSaleCount);

        // It does land in the no-purity bucket, so the purity rows still sum to every sale.
        Assert.Equal(report.TotalSaleCount, report.ByPurity.Sum(p => p.TotalSaleCount));
        Assert.Contains(report.ByPurity, p => p.Id is null && p.TotalSaleCount == 1);
    }

    [RequiresDockerFact]
    public async Task EveryBreakdownAddsBackUpToTheHeadline()
    {
        var (report, _) = await ReadAsync();

        Assert.Equal(report.TotalFineValueGoldGrams, report.ByPurity.Sum(p => p.TotalFineValueGoldGrams));
        Assert.Equal(report.TotalFineValueSilverGrams, report.ByPurity.Sum(p => p.TotalFineValueSilverGrams));
        Assert.Equal(report.TotalFineValueGoldGrams, report.ByCategory.Sum(c => c.TotalFineValueGoldGrams));
        Assert.Equal(report.TotalFineValueGoldGrams, report.ByStore.Sum(s => s.TotalFineValueGoldGrams));
        Assert.Equal(report.TotalFineValueGoldGrams, report.BySeller.Sum(s => s.TotalFineValueGoldGrams));

        // 14K holds three pieces — the ring, the one rung up twice and the unfinished card — and
        // carries the has of the two that could be valued.
        var karat14 = Assert.Single(report.ByPurity, p => p.Id == (int)Karat.Karat14);
        Assert.Equal(3, karat14.TotalSaleCount);
        Assert.Equal(RingSealed + RerungSealed, karat14.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task TheDailyGrain_TheRecordsAndThePulseRowsReadTheSameSeals()
    {
        var (report, _) = await ReadAsync();

        var day = Assert.Single(report.Daily);
        Assert.Equal(DateOnly.FromDateTime(SoldOn.UtcDateTime), day.Date);
        Assert.Equal(GoldSealed, day.FineValueGoldGrams);
        Assert.Equal(ChainSealed, day.FineValueSilverGrams);

        // All-time bests are folded out of that same series, so they cannot disagree with it.
        Assert.Equal(GoldSealed, report.Records.ByGold.Day?.FineValueGoldGrams);
        Assert.Equal(ChainSealed, report.Records.BySilver.Day?.FineValueSilverGrams);

        // The hour-of-day rhythm is a separate grouping over the same projection — one sale rung up
        // outside its window would show here as a hole.
        Assert.Equal(GoldSealed, report.Hourly.Sum(h => h.FineValueGoldGrams));
    }

    [RequiresDockerFact]
    public async Task ThePeriodBreakdown_CutsTheSameSealsFourWays_OnTheWindowsTheCalendarOpens()
    {
        var (report, _) = await ReadAsync();
        var breakdown = report.PeriodBreakdown;

        // Sold on Tuesday the 15th, read on Saturday the 19th: inside this week and this month, and not
        // today. Each list is the same six sales cut along a different edge.
        foreach (var rows in new[] { breakdown.ByCategory, breakdown.ByPurity, breakdown.BySeller, breakdown.ByStore })
        {
            Assert.Equal(Sales, rows.Sum(r => r.Month.SaleCount));
            Assert.Equal(GoldSealed, rows.Sum(r => r.Month.FineValueGoldGrams));
            Assert.Equal(ChainSealed, rows.Sum(r => r.Month.FineValueSilverGrams));
            Assert.Equal(Sales, rows.Sum(r => r.Week.SaleCount));
            Assert.Equal(GoldSealed, rows.Sum(r => r.Week.FineValueGoldGrams));
            Assert.Equal(0, rows.Sum(r => r.Day.SaleCount));
            Assert.Equal(0m, rows.Sum(r => r.Day.FineValueGoldGrams));
        }

        // The labels come off the catalogs the handler holds, never off a join of the period query's own.
        Assert.Contains(breakdown.ByCategory, c => c.Label == "YUZ" && c.Month.SaleCount == 5);
        Assert.Contains(breakdown.ByCategory, c => c.Label == "SAT" && c.Month.SaleCount == 1);
        Assert.Equal("Avcılar", Assert.Single(breakdown.ByStore).Label);
        Assert.Equal("Ayşe", Assert.Single(breakdown.BySeller).Label);

        var karat14 = Assert.Single(breakdown.ByPurity, p => p.Id == (int)Karat.Karat14);
        Assert.Equal(3, karat14.Month.SaleCount);
        Assert.Equal(RingSealed + RerungSealed, karat14.Month.FineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task NarrowedToOneStore_ThePeriodBreakdownCarriesNoStoreList()
    {
        var (report, _) = await ReadAsync();

        await using var context = fixture.CreateContext();
        var storeId = Assert.Single(report.PeriodBreakdown.ByStore).Id;

        var handler = new GetSalesReportQueryHandler(
            context,
            new FakeCurrentUser(),
            SeededGoldCoinCatalog.Over(context),
            new FixedTimeProvider(Now)
        );
        var narrowed = await handler.Handle(new GetSalesReportQuery(storeId), CancellationToken.None);

        Assert.Empty(narrowed.Value.PeriodBreakdown.ByStore);
        Assert.Equal(Sales, narrowed.Value.PeriodBreakdown.ByCategory.Sum(c => c.Month.SaleCount));
    }

    [RequiresDockerFact]
    public async Task AMonthWithNothingSold_ReadsNoughtRatherThanAGap()
    {
        var (report, _) = await ReadAsync();

        // SUM over no valued row is NULL in SQL, and the twenty-four month grid is added up rather than
        // reported — so every bucket the shop did not trade in has to arrive as a figure, not a hole.
        Assert.Equal(SalesWindow.MonthCount, report.Monthly.Count);

        var sold = Assert.Single(report.Monthly, m => m.SaleCount > 0);
        Assert.Equal(GoldSealed, sold.FineValueGoldGrams);
        Assert.Equal(ChainSealed, sold.FineValueSilverGrams);

        Assert.All(
            report.Monthly.Where(m => m.SaleCount == 0),
            m =>
            {
                Assert.Equal(0m, m.FineValueGoldGrams);
                Assert.Equal(0m, m.FineValueSilverGrams);
            }
        );
    }

    [RequiresDockerFact]
    public async Task Revenue_IsWhatThePiecesSoldFor_InTheShopsOwnCurrency()
    {
        var (report, _) = await ReadAsync();

        Assert.Equal(DisplayCurrency.TRY, report.Currency);

        // Every grain reads the same five prices: the day, the month it falls in, and each edge of the
        // period breakdown.
        Assert.Equal(RevenueInLira, Assert.Single(report.Daily).Revenue);
        Assert.Equal(RevenueInLira, Assert.Single(report.Monthly, m => m.SaleCount > 0).Revenue);
        Assert.All(report.Monthly.Where(m => m.SaleCount == 0), m => Assert.Equal(0m, m.Revenue));

        var breakdown = report.PeriodBreakdown;

        foreach (var rows in new[] { breakdown.ByCategory, breakdown.ByPurity, breakdown.BySeller, breakdown.ByStore })
        {
            Assert.Equal(RevenueInLira, rows.Sum(r => r.Month.Revenue));
            Assert.Equal(RevenueInLira, rows.Sum(r => r.Week.Revenue));
            Assert.Equal(0m, rows.Sum(r => r.Day.Revenue));
        }
    }

    [RequiresDockerFact]
    public async Task ASaleInAnotherCurrency_IsCountedAndNamed_NeverAddedToTheLira()
    {
        var (report, _) = await ReadAsync();

        // Five hundred dollars added to sixty thousand lira is a number in no unit. The watch stays one
        // of the six sales, its price stays out of the sum, and the report says how many such sales
        // there are so the screen can.
        Assert.Equal(Sales, report.TotalSaleCount);
        Assert.Equal(1, report.Daily.Sum(d => d.OtherCurrencySaleCount));
        Assert.NotEqual(RevenueInLira + WatchPriceUsd, Assert.Single(report.Daily).Revenue);

        var watches = Assert.Single(report.PeriodBreakdown.ByCategory, c => c.Label == "SAT");
        Assert.Equal(1, watches.Month.SaleCount);
        Assert.Equal(0m, watches.Month.Revenue);
    }

    [RequiresDockerFact]
    public async Task ReadAsOfADay_ThatDayIsItsToday()
    {
        var soldOn = DateOnly.FromDateTime(SoldOn.UtcDateTime);

        var (report, _) = await ReadAsync(new GetSalesReportQuery(AsOf: soldOn));

        // The three periods open where that day's did: the Tuesday itself, the Monday before it, the
        // first of its month.
        Assert.Equal(soldOn, report.PeriodStarts.Day);
        Assert.Equal(new DateOnly(2026, 9, 14), report.PeriodStarts.Week);
        Assert.Equal(new DateOnly(2026, 9, 1), report.PeriodStarts.Month);

        // Read live four days later, the same six sales were "this week" and not "today". Read as of
        // their own day, they are that day's.
        foreach (var rows in new[] { report.PeriodBreakdown.ByCategory, report.PeriodBreakdown.BySeller })
        {
            Assert.Equal(Sales, rows.Sum(r => r.Day.SaleCount));
            Assert.Equal(RevenueInLira, rows.Sum(r => r.Day.Revenue));
        }

        Assert.Equal(GoldSealed, Assert.Single(report.Daily).FineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task ReadAsOfADay_NothingSoldAfterItIsInTheReport()
    {
        // The day before the sales. A report as of Monday must not know what Tuesday sold — in its
        // headline, its daily series, its records or its lists.
        var (report, _) = await ReadAsync(new GetSalesReportQuery(AsOf: new DateOnly(2026, 9, 14)));

        Assert.Equal(0, report.TotalSaleCount);
        Assert.Equal(0m, report.TotalFineValueGoldGrams);
        Assert.Empty(report.Daily);
        Assert.Null(report.Records.ByGold.Day);
        Assert.Empty(report.PeriodBreakdown.ByCategory);
        Assert.Empty(report.Hourly);
    }

    [RequiresDockerFact]
    public async Task ADayThatHasNotEnded_IsReadLive()
    {
        var today = DateOnly.FromDateTime(Now.UtcDateTime);

        // Today asked for by its date, and a day that has not come: both are the report as it stands
        // now. There is no "as of tomorrow" to read.
        var (asOfToday, _) = await ReadAsync(new GetSalesReportQuery(AsOf: today));
        var (asOfTomorrow, _) = await ReadAsync(new GetSalesReportQuery(AsOf: today.AddDays(1)));

        Assert.Equal(today, asOfToday.PeriodStarts.Day);
        Assert.Equal(today, asOfTomorrow.PeriodStarts.Day);
        Assert.Equal(Sales, asOfTomorrow.TotalSaleCount);
    }
}
