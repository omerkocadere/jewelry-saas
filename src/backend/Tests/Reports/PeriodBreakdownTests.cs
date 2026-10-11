using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Covers the fold that turns the period query's rows into the four lists the dashboard's period report
/// prints. The query around it is EF plumbing; every rule worth breaking is here.
/// </summary>
public class PeriodBreakdownTests
{
    private static readonly DateTimeOffset Monday = new(2026, 9, 14, 10, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<int, string> Categories = new() { [1] = "YUZ", [2] = "BLZ" };
    private static readonly Dictionary<int, string> Stores = new() { [10] = "Avcılar", [11] = "Kadıköy" };

    /// <summary>The coin catalog: one çeyrek, 22 ayar like every coin Turkey mints.</summary>
    private static readonly Dictionary<int, SoldCoin> Coins = new() { [3] = new SoldCoin("CEYREK", Karat.Karat22) };
    private static readonly HashSet<int> NobodyDeleted = [];

    /// <summary>One row as the query returns it, with the same figure in every period unless told otherwise.</summary>
    private static PeriodCell Cell(
        int? sellerId,
        string sellerName,
        int categoryId = 1,
        int storeId = 10,
        Karat? purity = Karat.Karat22,
        int count = 1,
        decimal? gold = 1m,
        decimal? silver = null,
        int? dayCount = null,
        DateTimeOffset? lastSoldAt = null,
        decimal? revenue = 1_000m,
        decimal? dayRevenue = null
    ) =>
        new()
        {
            SellerId = sellerId,
            SellerName = sellerName,
            CategoryId = categoryId,
            StoreId = storeId,
            Purity = purity,
            LastSoldAt = lastSoldAt ?? Monday,
            DayCount = dayCount ?? count,
            DayGold = gold,
            DaySilver = silver,
            DayRevenue = dayRevenue ?? revenue,
            WeekCount = count,
            WeekGold = gold,
            WeekSilver = silver,
            WeekRevenue = revenue,
            MonthCount = count,
            MonthGold = gold,
            MonthSilver = silver,
            MonthRevenue = revenue,
        };

    [Fact]
    public void TheScalesGrams_AreSummedPerPeriod_AndAWeightlessCellAddsNone()
    {
        var breakdown = PeriodBreakdown.Build(
            [
                new PeriodCell
                {
                    SellerId = 7,
                    SellerName = "Ayşe",
                    CategoryId = 1,
                    StoreId = 10,
                    Purity = Karat.Karat22,
                    LastSoldAt = Monday,
                    DayGrams = 1.85m,
                    WeekGrams = 1.85m + 4.10m,
                    MonthGrams = 1.85m + 4.10m + 9.00m,
                },
                // A watch has no purity and no weight: its cell carries none, which is nought grams.
                new PeriodCell
                {
                    SellerId = 7,
                    SellerName = "Ayşe",
                    CategoryId = 2,
                    StoreId = 10,
                    Purity = null,
                    LastSoldAt = Monday,
                },
            ],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        var karat22 = Assert.Single(breakdown.ByPurity, r => r.Id == (int)Karat.Karat22);
        Assert.Equal(1.85m, karat22.Day.WeightGrams);
        Assert.Equal(5.95m, karat22.Week.WeightGrams);
        Assert.Equal(14.95m, karat22.Month.WeightGrams);

        var noPurity = Assert.Single(breakdown.ByPurity, r => r.Id is null);
        Assert.Equal(0m, noPurity.Month.WeightGrams);
    }

    [Fact]
    public void EveryDimension_AddsBackUpToTheSameTotal()
    {
        var breakdown = PeriodBreakdown.Build(
            [
                Cell(7, "Ayşe", categoryId: 1, storeId: 10, purity: Karat.Karat22, count: 2, gold: 20.500m),
                Cell(7, "Ayşe", categoryId: 2, storeId: 11, purity: Karat.Karat14, count: 1, gold: 3.250m),
                Cell(8, "Mehmet", categoryId: 2, storeId: 10, purity: Karat.Karat22, count: 4, gold: 41.125m),
            ],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        foreach (var rows in new[] { breakdown.ByCategory, breakdown.ByPurity, breakdown.BySeller, breakdown.ByStore })
        {
            Assert.Equal(7, rows.Sum(r => r.Month.SaleCount));
            Assert.Equal(64.875m, rows.Sum(r => r.Month.FineValueGoldGrams));
        }
    }

    [Fact]
    public void ARow_KeepsItsThreePeriodsApart()
    {
        var breakdown = PeriodBreakdown.Build(
            [Cell(7, "Ayşe", count: 5, dayCount: 2)],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        var row = Assert.Single(breakdown.ByCategory);
        Assert.Equal(2, row.Day.SaleCount);
        Assert.Equal(5, row.Week.SaleCount);
        Assert.Equal(5, row.Month.SaleCount);
    }

    [Fact]
    public void ACategory_CarriesItsCode_AndAStoreItsName()
    {
        var breakdown = PeriodBreakdown.Build(
            [Cell(7, "Ayşe", categoryId: 2, storeId: 11)],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        var category = Assert.Single(breakdown.ByCategory);
        Assert.Equal(2, category.Id);
        Assert.Equal("BLZ", category.Label);

        var store = Assert.Single(breakdown.ByStore);
        Assert.Equal(11, store.Id);
        Assert.Equal("Kadıköy", store.Label);
    }

    [Fact]
    public void Purity_IsLabelledWithItsNumber_AndAPieceWithoutOneKeepsANullId()
    {
        var breakdown = PeriodBreakdown.Build(
            [
                Cell(7, "Ayşe", purity: Karat.Silver925),
                Cell(7, "Ayşe", purity: null),
                Cell(7, "Ayşe", purity: Karat.Karat14),
            ],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        // Ascending, with the no-purity bucket last — the order the twelve-month purity rows already use.
        Assert.Equal([14, 925, null], breakdown.ByPurity.Select(r => r.Id));
        Assert.Equal(["14", "925", string.Empty], breakdown.ByPurity.Select(r => r.Label));
    }

    [Fact]
    public void ASellerRenamedMidPeriod_IsOneRow_UnderTheNameTheyGoByNow()
    {
        var breakdown = PeriodBreakdown.Build(
            [
                Cell(7, "Ayşe Yılmaz", count: 2, lastSoldAt: Monday),
                Cell(7, "Ayşe Demir", count: 3, lastSoldAt: Monday.AddDays(2)),
            ],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        var seller = Assert.Single(breakdown.BySeller);
        Assert.Equal(7, seller.Id);
        Assert.Equal("Ayşe Demir", seller.Label);
        Assert.Equal(5, seller.Month.SaleCount);
    }

    [Fact]
    public void SellersWithNoAccountBehindThem_StayApartByName()
    {
        // A removed account leaves the snapshot name and no id. Folding those onto one key would sum two
        // different people's weeks into a total nobody earned.
        var breakdown = PeriodBreakdown.Build(
            [Cell(null, "Ali", count: 2), Cell(null, "Veli", count: 3)],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        Assert.Equal(2, breakdown.BySeller.Count);
        Assert.Equal(2, Assert.Single(breakdown.BySeller, r => r.Label == "Ali").Month.SaleCount);
        Assert.Equal(3, Assert.Single(breakdown.BySeller, r => r.Label == "Veli").Month.SaleCount);
    }

    [Fact]
    public void ADeletedSeller_IsMarked_AndNothingElseEverIs()
    {
        var breakdown = PeriodBreakdown.Build(
            [Cell(7, "Ayşe"), Cell(8, "Mehmet")],
            Categories,
            Coins,
            Stores,
            deletedSellerIds: new HashSet<int> { 7 }
        );

        Assert.True(Assert.Single(breakdown.BySeller, r => r.Id == 7).IsDeleted);
        Assert.False(Assert.Single(breakdown.BySeller, r => r.Id == 8).IsDeleted);

        // Category 7 would collide with seller 7 if the flag were read off the id alone.
        var collided = PeriodBreakdown.Build(
            [Cell(8, "Mehmet", categoryId: 7)],
            new Dictionary<int, string> { [7] = "KLY" },
            Coins,
            Stores,
            deletedSellerIds: new HashSet<int> { 7 }
        );

        Assert.False(Assert.Single(collided.ByCategory).IsDeleted);
    }

    [Fact]
    public void ASaleNothingValued_IsCountedAndAddsNoGrams()
    {
        var breakdown = PeriodBreakdown.Build(
            [Cell(7, "Ayşe", count: 1, gold: null), Cell(7, "Ayşe", count: 1, gold: 2.500m)],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        var row = Assert.Single(breakdown.ByCategory);
        Assert.Equal(2, row.Month.SaleCount);
        Assert.Equal(2.500m, row.Month.FineValueGoldGrams);
        Assert.Equal(0m, row.Month.FineValueSilverGrams);
    }

    [Fact]
    public void NarrowedToOneStore_TheStoreListIsLeftEmpty()
    {
        // A one-row breakdown of the store the caller already picked says nothing — the same rule the
        // twelve-month store series follows.
        var breakdown = PeriodBreakdown.Build([Cell(7, "Ayşe")], Categories, Coins, storeNames: null, NobodyDeleted);

        Assert.Empty(breakdown.ByStore);
        Assert.Single(breakdown.ByCategory);
    }

    [Fact]
    public void Revenue_AddsBackUpAlongEveryEdge_AndKeepsItsPeriod()
    {
        var breakdown = PeriodBreakdown.Build(
            [
                Cell(
                    7,
                    "Ayşe",
                    categoryId: 1,
                    storeId: 10,
                    purity: Karat.Karat22,
                    revenue: 85_000m,
                    dayRevenue: 12_400m
                ),
                Cell(7, "Ayşe", categoryId: 2, storeId: 11, purity: Karat.Karat14, revenue: 9_500.50m, dayRevenue: 0m),
                Cell(8, "Mehmet", categoryId: 2, storeId: 10, purity: Karat.Karat22, revenue: 41_000m, dayRevenue: 0m),
            ],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        foreach (var rows in new[] { breakdown.ByCategory, breakdown.ByPurity, breakdown.BySeller, breakdown.ByStore })
        {
            Assert.Equal(135_500.50m, rows.Sum(r => r.Month.Revenue));
            Assert.Equal(135_500.50m, rows.Sum(r => r.Week.Revenue));
            Assert.Equal(12_400m, rows.Sum(r => r.Day.Revenue));
        }
    }

    [Fact]
    public void ACellSoldOnlyInAnotherCurrency_AddsNoughtToRevenue_AndKeepsItsCount()
    {
        // SUM over rows that all carried NULL — every sale in the cell was rung up in dollars — is NULL,
        // not nought. The row is still three sales; it is simply in no lira figure.
        var breakdown = PeriodBreakdown.Build(
            [Cell(7, "Ayşe", count: 3, revenue: null)],
            Categories,
            Coins,
            Stores,
            NobodyDeleted
        );

        var seller = Assert.Single(breakdown.BySeller);
        Assert.Equal(3, seller.Month.SaleCount);
        Assert.Equal(0m, seller.Month.Revenue);
    }
}
