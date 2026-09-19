using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Pins the pruning claim on <see cref="GetSalesReportQueryHandler.MeasuredSale"/>, and that the has a
/// sale is measured in really comes off a seal — one of the two, never their sum.
/// </summary>
/// <remarks>
/// <para>Every aggregation on the sales report composes on one wide projection, which carries a
/// category code, a store name and a <c>DATEDIFF</c> that only the dimension queries read. The
/// claim written on it — that EF drops the members a given aggregation never touches, so the daily
/// and hourly queries pay for neither join nor the date arithmetic — was reasoned, not measured,
/// while every neighbouring performance note in that file cites a number.</para>
///
/// <para><b>It is worth pinning rather than trusting.</b> The daily query is the one unbounded read
/// on the page: two joins it does not need would be carried across a tenant's entire sold history,
/// on exactly the query the covering index was added for. And this is a query-pipeline behaviour,
/// not a language guarantee — an EF upgrade is free to change it, silently, with no build error.</para>
///
/// <para>Reads the emitted SQL through <c>ToQueryString()</c>, which needs a configured provider but
/// never opens the connection — so this runs anywhere <c>dotnet test</c> does.</para>
/// </remarks>
public class SalesProjectionTests
{
    private static ApplicationDbContext CreateContext() => ModelOnlyContext.Create();

    /// <summary>The daily grain: group by calendar day, sum the two has figures.</summary>
    private static string DailySql(ApplicationDbContext db) =>
        GetSalesReportQueryHandler
            .Measure(db.Products.AsNoTracking().Where(p => p.SoldAt != null), DocumentSeal.PerProduct(db))
            .GroupBy(x => new
            {
                x.Year,
                x.Month,
                x.Day,
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                SaleCount = g.Count(),
                FineGold = g.Sum(x => x.FineGold),
                FineSilver = g.Sum(x => x.FineSilver),
            })
            .ToQueryString();

    [Fact]
    public void DailyGrain_DropsTheCategoryAndStoreJoinsItNeverReads()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        Assert.DoesNotContain("Categories", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stores", sql, StringComparison.OrdinalIgnoreCase);

        // Two joins, and exactly two: the LEFT JOIN onto the sealed legs, and that subquery's own INNER
        // JOIN through SaleDocuments — which is what scopes it to the tenant. A third would mean
        // something the daily grain never reads has crept back in.
        Assert.Equal(2, sql.Split("JOIN", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void DailyGrain_DropsTheDateDiffOnlyTheDimensionQueriesRead()
    {
        using var db = CreateContext();

        Assert.DoesNotContain("DATEDIFF", DailySql(db), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DailyGrain_ReadsTheSealedHasAndSumsItOnTheServer()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        // The counterweight to the assertions above: they would also pass if the projection had been
        // pruned into uselessness. This is the measure the whole report is denominated in, and the
        // point of the change is that it is read rather than recomputed — so both seals have to be in
        // the query and the product's weight columns must not be doing the work.
        Assert.Contains("SUM(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SoldFineValue", sql, StringComparison.Ordinal);
        Assert.Contains("SaleDocumentItems", sql, StringComparison.Ordinal);
        Assert.Contains("SaleDocuments", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("NetWeight", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTwoSeals_AreCoalescedRatherThanAdded()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        // A piece the fiş door sold carries the same figure twice — once on its row, once on its leg.
        // Summing the two would double every sale made at the till, silently and by exactly 100%, and
        // the emitted SQL is the only place that choice is visible.
        // The table alias is EF's to choose, so the pin is the pair of columns and the function around
        // them — never an addition between them.
        Assert.Matches(@"COALESCE\(\[\w+\]\.\[SoldFineValue\], \[\w+\]\.\[FineValue\]\)", sql);
    }
}
