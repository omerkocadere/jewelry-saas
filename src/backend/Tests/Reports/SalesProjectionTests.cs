using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Pins the pruning claim on <see cref="GetSalesReportQueryHandler.MeasuredSale"/>.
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
    /// <summary>Enough of an <see cref="ICurrentUser"/> for the tenant query filter to compose.</summary>
    private sealed class TenantUser : ICurrentUser
    {
        public int? UserId => 1;
        public string? UserName => "test";
        public string? Email => "test@example.com";
        public string? FirstName => "Test";
        public string? LastName => "User";
        public string? PhoneNumber => null;
        public IEnumerable<string> Roles => ["TenantAdmin"];
        public bool IsAuthenticated => true;
        public bool IsTenantAdmin => true;
        public bool IsSuperAdmin => false;
        public bool IsStoreStaff => false;
        public bool IsStockOfficer => false;
        public int? TenantId => 1;
        public int? StoreId => null;
        public int? ImpersonatorId => null;
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            // Never connected to — ToQueryString only needs the provider to build SQL.
            .UseSqlServer("Server=(local);Database=none;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        return new ApplicationDbContext(options, new TenantUser());
    }

    /// <summary>The daily grain: group by calendar day, sum the two weights.</summary>
    private static string DailySql(ApplicationDbContext db) =>
        GetSalesReportQueryHandler
            .Measure(db.Products.AsNoTracking().Where(p => p.SoldAt != null))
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
                PureGold = g.Sum(x => x.PureGold),
                PureSilver = g.Sum(x => x.PureSilver),
            })
            .ToQueryString();

    [Fact]
    public void DailyGrain_DropsTheCategoryAndStoreJoinsItNeverReads()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        Assert.DoesNotContain("Categories", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stores", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("JOIN", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DailyGrain_DropsTheDateDiffOnlyTheDimensionQueriesRead()
    {
        using var db = CreateContext();

        Assert.DoesNotContain("DATEDIFF", DailySql(db), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DailyGrain_KeepsTheFinenessArithmeticItDoesRead()
    {
        using var db = CreateContext();

        var sql = DailySql(db);

        // The counterweight to the assertions above: they would also pass if the projection had been
        // pruned into uselessness. The weights are what this query exists to sum.
        Assert.Contains("SUM(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NetWeight", sql, StringComparison.OrdinalIgnoreCase);
    }
}
