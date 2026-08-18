using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// The twelve count/weight buckets a scan aggregation carries — one <c>Count</c>/<c>GrossWeight</c>
/// pair per scan result kind (Stock, Found, Missing, Surplus, StateChanged, TagsScanned). Defined
/// once here and shared by the finest-grain query row (<c>ScanBreakdownRow</c>) and both breakdown
/// DTOs (<see cref="PurityBreakdownDto"/>, <see cref="CategoryBreakdownDto"/>), which differ only in
/// their grouping key.
/// <para><b>Why <see cref="PrecisionAttribute"/> sits on a DTO.</b> <c>ScanBreakdownRow</c> is
/// materialized by <c>Database.SqlQuery</c>, which builds an <i>ad-hoc</i> type outside the model —
/// so the <c>IEntityTypeConfiguration</c> classes that carry every other <c>HasPrecision</c> never
/// run for it, and without an explicit store type the SQL Server provider warns once per decimal
/// that values may be silently truncated. Mapping attributes are the documented way to configure an
/// unmapped <c>SqlQuery</c> type. <c>9,2</c> matches both the column being summed
/// (<c>InventoryStockProductSnapshot.GrossWeight</c>) and the whole-scan totals on
/// <c>InventoryStock</c>; every row here is a finer grain than those totals, so it cannot overflow
/// what they already accept. The attribute is inert on the two rollup DTOs, which EF never
/// materializes — they are summed in memory.</para>
/// </summary>
public abstract record ScanBucketMetrics
{
    public int StockAtCount { get; init; }

    [Precision(9, 2)]
    public decimal StockGrossWeight { get; init; }

    public int FoundCount { get; init; }

    [Precision(9, 2)]
    public decimal FoundGrossWeight { get; init; }

    public int MissingCount { get; init; }

    [Precision(9, 2)]
    public decimal MissingGrossWeight { get; init; }

    public int SurplusCount { get; init; }

    [Precision(9, 2)]
    public decimal SurplusGrossWeight { get; init; }

    public int StateChangedCount { get; init; }

    [Precision(9, 2)]
    public decimal StateChangedGrossWeight { get; init; }

    public int TagsScannedCount { get; init; }

    [Precision(9, 2)]
    public decimal TagsScannedGrossWeight { get; init; }
}
