using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Pins what the sales report's one projection asks the database for: which rows are a sale, which seal
/// the has is read from, and what the unbounded daily query does not read.
/// </summary>
/// <remarks>
/// <para>Every aggregation on the sales report composes on
/// <see cref="GetSalesReportQueryHandler.Measure"/>, which joins each fiş line to its product card for
/// two columns only the dimension queries read. The daily query is the one unbounded read on the page —
/// it runs across a tenant's whole history — so what it leaves unread is worth pinning rather than
/// trusting: a card column it started to read would put the card table back into a plan SQL Server can
/// otherwise drop it from.</para>
///
/// <para>Reads the emitted SQL through <c>ToQueryString()</c>, which needs a configured provider but
/// never opens the connection — so this runs anywhere <c>dotnet test</c> does.</para>
/// </remarks>
public class SalesProjectionTests
{
    private static ApplicationDbContext CreateContext() => ModelOnlyContext.Create();

    private static IQueryable<GetSalesReportQueryHandler.MeasuredSale> Sales(
        ApplicationDbContext db,
        DateTimeOffset? since = null
    ) =>
        GetSalesReportQueryHandler.Measure(
            db.SaleDocuments.AsNoTracking()
                .Where(d => d.Status == SaleDocumentStatus.Completed)
                .WhereIf(since.HasValue, d => d.OccurredAt >= since!.Value),
            db.Products.AsNoTracking().WithDeleted(),
            DisplayCurrency.TRY
        );

    /// <summary>The daily grain: group by calendar day, sum the pieces, the two has figures and what they sold for.</summary>
    private static string DailySql(ApplicationDbContext db) =>
        Sales(db)
            .GroupBy(x => x.DayIndex)
            .Select(g => new
            {
                DayIndex = g.Key,
                SaleCount = g.Sum(x => x.Pieces),
                FineGold = g.Sum(x => x.FineGold),
                FineSilver = g.Sum(x => x.FineSilver),
                Revenue = g.Sum(x => x.Revenue),
                ShelfCount = g.Count(x => x.Shelf),
                OtherCurrency = g.Sum(x => x.OtherCurrency ? x.Pieces : 0),
            })
            .ToQueryString();

    [Fact]
    public void ASale_IsAGoodsLineOfACompletedFis_AndAProductLineIsOne()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        Assert.Contains("[SaleDocuments]", sql, StringComparison.Ordinal);
        Assert.Contains("[SaleDocumentItems]", sql, StringComparison.Ordinal);

        // Money handed over is an item line too, and is not a sale. The second half is the trap: a
        // product line carries no kind at all, and in SQL `NULL <> 1` is not true — so without the
        // IS NULL arm every barcoded piece would fall out of the report with the cash.
        Assert.Contains("[Kind] <> 1 OR ", sql, StringComparison.Ordinal);
        Assert.Contains("[Kind] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void DailyGrain_ReadsNothingOffTheCard_NorAnyCatalog()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        // A category's code, a coin's code and a store's name are catalogs the handler holds; no
        // grouping joins them.
        Assert.DoesNotContain("Categories", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stores", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GoldCoins", sql, StringComparison.OrdinalIgnoreCase);

        // The card is joined for its category and the day it was taken in, and the daily grain reads
        // neither — which leaves a left join on a unique key with no column read, and that is what
        // lets SQL Server drop the card table from the plan.
        Assert.DoesNotContain("[CategoryId]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[Created]", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void DailyGrain_BucketsOnTheUtcDay_NeverOnTheStampedClock()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        // DATEPART reads the clock a datetimeoffset was stamped with; DATEDIFF from the epoch counts
        // UTC days. And not AT TIME ZONE, which says the same thing at sixty times the CPU.
        Assert.Contains("DATEDIFF(day", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DATEPART", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AT TIME ZONE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DailyGrain_ReadsTheSealedHasAndSumsItOnTheServer()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        // The counterweight to the assertions above: they would also pass if the projection had been
        // pruned into uselessness. This is the measure the whole report is denominated in, and it is
        // read off the line's seal rather than recomputed — so the seal has to be in the query and no
        // weight column may be doing the work.
        Assert.Contains("SUM(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[FineValue]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("NetWeight", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void DailyGrain_SumsWhatTheLinesSoldFor_AndAsksWhichCurrencyEachFisWasIn()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        // The line total alone would add dollars to lira. The currency test is what keeps a fiş written
        // in another one out of the sum and in the count beside it.
        Assert.Contains("[LineTotal]", sql, StringComparison.Ordinal);
        Assert.Contains("[Currency]", sql, StringComparison.Ordinal);
    }

    /// <summary>The period report's one grouping: seller × goods × store × purity, three windows each.</summary>
    private static string PeriodSql(ApplicationDbContext db)
    {
        var monthStart = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

        return GetSalesReportQueryHandler
            .PeriodCells(
                Sales(db, monthStart),
                dayStart: monthStart.AddDays(18),
                weekStart: monthStart.AddDays(13),
                monthStart
            )
            .ToQueryString();
    }

    [Fact]
    public void PeriodBreakdown_GroupsOnIdsAlone()
    {
        using var db = CreateContext();

        var sql = PeriodSql(db);

        // The card for its category, and no catalog: a category code or a store name read here would
        // bring its table back on a query that runs on every dashboard load.
        Assert.Contains("[CategoryId]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("Categories", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stores", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GoldCoins", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DATEDIFF", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PeriodBreakdown_ReadsTheSealedHasAndTheLineTotal()
    {
        using var db = CreateContext();

        var sql = PeriodSql(db);

        Assert.Contains("[FineValue]", sql, StringComparison.Ordinal);
        Assert.Contains("[LineTotal]", sql, StringComparison.Ordinal);
        Assert.Contains("[Currency]", sql, StringComparison.Ordinal);
        // The has is the seal, never a weight times a purity: the only weight the query reads is the
        // scale's own, for the grams column — no gross weight, no recomputed fineness.
        Assert.DoesNotContain("GrossWeight", sql, StringComparison.Ordinal);
    }

    /// <summary>The INCLUDE list of the index keyed on exactly <paramref name="key"/>.</summary>
    /// <remarks>The design-time model: the one a context runs on is read-optimised and keeps no INCLUDE list.</remarks>
    private static IReadOnlyList<string> Covered<TEntity>(ApplicationDbContext db, params string[] key)
    {
        var model = db.GetService<IDesignTimeModel>().Model;

        var index = Assert.Single(
            model.FindEntityType(typeof(TEntity))!.GetIndexes(),
            i => i.Properties.Select(p => p.Name).SequenceEqual(key)
        );

        return index.GetIncludeProperties() ?? [];
    }

    [Fact]
    public void TheFisIndex_CoversWhatTheReportReadsOfAFis()
    {
        using var db = CreateContext();

        // Every aggregation reads each completed fiş of its window. A column the index does not carry
        // sends the read back to the clustered index — the whole document row, notes and all — once
        // per aggregation, on every dashboard load.
        var covered = Covered<SaleDocument>(db, nameof(SaleDocument.TenantId), nameof(SaleDocument.OccurredAt));

        Assert.Contains(nameof(SaleDocument.Status), covered);
        Assert.Contains(nameof(SaleDocument.StoreId), covered);
        Assert.Contains(nameof(SaleDocument.Kind), covered);
        Assert.Contains(nameof(SaleDocument.Currency), covered);
        Assert.Contains(nameof(SaleDocument.SellerId), covered);
        Assert.Contains(nameof(SaleDocument.SellerFullName), covered);
    }

    [Fact]
    public void TheLineIndex_CoversWhatTheReportReadsOfALine()
    {
        using var db = CreateContext();

        // Keyed by the pair the foreign key to the fiş is made of: every read of the lines names the tenant too.
        var covered = Covered<SaleDocumentItem>(
            db,
            nameof(SaleDocumentItem.TenantId),
            nameof(SaleDocumentItem.SaleDocumentId)
        );

        Assert.Contains(nameof(SaleDocumentItem.ProductId), covered);
        Assert.Contains(nameof(SaleDocumentItem.Kind), covered);
        Assert.Contains(nameof(SaleDocumentItem.GoldCoinId), covered);
        Assert.Contains(nameof(SaleDocumentItem.Purity), covered);
        Assert.Contains(nameof(SaleDocumentItem.Quantity), covered);
        Assert.Contains(nameof(SaleDocumentItem.LineTotal), covered);
        Assert.Contains(nameof(SaleDocumentItem.FineValue), covered);
        Assert.Contains(nameof(SaleDocumentItem.NetWeight), covered);
    }
}
