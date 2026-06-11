using KuyumSmart.Application.InventoryStocks.Common;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

// Keyless configuration required because PurityBreakdownDto is returned by Database.SqlQuery<T>().
// Without this, EF Core warns about missing precision/scale for all decimal columns.
public sealed class PurityBreakdownDtoConfiguration : IEntityTypeConfiguration<PurityBreakdownDto>
{
    public void Configure(EntityTypeBuilder<PurityBreakdownDto> builder)
    {
        builder.HasNoKey();

        builder.Property(x => x.StockGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.FoundGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.MissingGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.SurplusGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.StateChangedGrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.TagsScannedGrossWeight).HasPrecision(9, 3);
    }
}
