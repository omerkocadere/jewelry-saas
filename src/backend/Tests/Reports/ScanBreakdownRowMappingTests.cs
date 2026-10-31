using System.Reflection;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Pins the store type on the decimal buckets <see cref="ScanBreakdownRow"/> inherits from
/// <see cref="ScanBucketMetrics"/>.
/// </summary>
/// <remarks>
/// <para><c>GetInventoryScanReportQuery</c> materializes this row through <c>Database.SqlQuery</c>,
/// which builds an <i>ad-hoc</i> type outside the model. None of the
/// <c>IEntityTypeConfiguration</c> classes — where every other <c>HasPrecision</c> in this codebase
/// lives — run for such a type, and there is no global decimal convention, so without the mapping
/// attribute the six weight buckets fall back to the provider default and SQL Server warns, once
/// per property, that values may be silently truncated.</para>
///
/// <para><b>Worth pinning rather than trusting.</b> Nothing about that configuration is reachable
/// from the query: it is a mapping attribute on a DTO, applied by a mechanism no other property in
/// this model uses. Deleting it, or adding a seventh bucket without it, breaks nothing at build
/// time and nothing at run time — it only re-opens the truncation warning, in a log nobody reads.</para>
///
/// <para>Both tests are model-only: compiling a query needs a configured provider, never a
/// reachable server — so this runs anywhere <c>dotnet test</c> does.</para>
/// </remarks>
public class ScanBreakdownRowMappingTests
{
    [Fact]
    public void ScanBreakdownRow_DeclaresAnExplicitStoreTypeForEveryDecimalBucket()
    {
        List<string> warnings = [];
        using var db = ModelOnlyContext.WithOwnModel(o =>
            o.LogTo(warnings.Add, [SqlServerEventId.DecimalTypeDefaultWarning])
        );

        // Any SELECT will do — compiling the query is what forces EF to build, and validate, the
        // ad-hoc type. ToQueryString() stops short of opening a connection.
        _ = db
            .Database.SqlQuery<ScanBreakdownRow>(
                $"SELECT 0 AS MetalType, 0 AS Purity, 0 AS CategoryId, '' AS CategoryName"
            )
            .ToQueryString();

        Assert.Empty(warnings);
    }

    [Fact]
    public void EveryDecimalBucket_CarriesTheSameShapeAsTheGramWeightItSums()
    {
        using var db = ModelOnlyContext.Create();

        // The counterweight to the assertion above, which would also pass on some arbitrary
        // precision: these buckets are SUMs over InventoryStockProductSnapshot.GrossWeight, at a
        // finer grain than the whole-scan totals on InventoryStock, so the stored gram-weight shape
        // is the one they cannot overflow. Read from the model rather than restated, so that
        // widening the stored column surfaces here instead of drifting silently.
        var stored = db
            .Model.FindEntityType(typeof(InventoryStockProductSnapshot))!
            .GetProperty(nameof(InventoryStockProductSnapshot.GrossWeight));

        var buckets = typeof(ScanBucketMetrics).GetProperties().Where(p => p.PropertyType == typeof(decimal)).ToList();

        Assert.NotEmpty(buckets);

        foreach (var bucket in buckets)
        {
            var precision = bucket.GetCustomAttribute<PrecisionAttribute>();

            Assert.NotNull(precision);
            Assert.Equal(stored.GetPrecision(), precision.Precision);
            Assert.Equal(stored.GetScale(), precision.Scale);
        }
    }
}
