using KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

// ScanBreakdownRow is the single projection type returned by Database.SqlQuery<T> in
// GetInventoryScanReportQuery — it is never persisted. Registering it keeps decimal precision
// configured (no model-validation warning), while ToTable((string?)null) leaves it mapped to NO
// table so migrations never emit a throwaway table for it. See EF Core keyless-entity-types docs.
public sealed class ScanBreakdownRowConfiguration : IEntityTypeConfiguration<ScanBreakdownRow>
{
    public void Configure(EntityTypeBuilder<ScanBreakdownRow> builder)
    {
        builder.HasNoKey();
        builder.ToTable((string?)null);

        builder.Property(x => x.StockGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.FoundGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.MissingGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.SurplusGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.StateChangedGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.TagsScannedGrossWeight).HasPrecision(9, 3);
    }
}
