using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        // Primary key - Identity column
        builder.Property(r => r.Id).ValueGeneratedOnAdd();

        // CurrencyCode - stored as string for readability (e.g., "XAU_TRY")
        builder.Property(r => r.CurrencyCode).HasConversion<string>().HasMaxLength(10).IsRequired();

        // Provider - stored as int (enum)
        builder.Property(r => r.Provider).IsRequired();

        // Decimal properties with precision (18, 3) — 3 decimal places sufficient for metal and FX rates
        builder.Property(r => r.BuyingPrice).HasPrecision(18, 3).IsRequired();
        builder.Property(r => r.SellingPrice).HasPrecision(18, 3).IsRequired();

        // DateTimeOffset properties
        builder.Property(r => r.RateDate).IsRequired();
        builder.Property(r => r.QueryDate).IsRequired();

        // Standalone index for the snapshot window filter:
        //   WHERE [QueryDate] >= {cutoff}
        // QueryDate is the third key column on the composite index below, so the range predicate
        // alone cannot use that index as a seek. This standalone index lets SQL Server seek
        // directly to the cutoff boundary and scan only recent rows regardless of table size.
        // Included columns cover the full SELECT list, avoiding heap lookups entirely.
        builder
            .HasIndex(r => r.QueryDate)
            .IncludeProperties(r => new
            {
                r.Provider,
                r.CurrencyCode,
                r.BuyingPrice,
                r.SellingPrice,
            });

        // Composite covering index for the snapshot ROW_NUMBER query:
        //   ROW_NUMBER() OVER (PARTITION BY Provider, CurrencyCode ORDER BY QueryDate DESC)
        // Column order matches PARTITION BY + ORDER BY so SQL Server uses an index seek
        // with row-goal early termination (top-N-per-partition without a full table scan).
        builder
            .HasIndex(r => new
            {
                r.Provider,
                r.CurrencyCode,
                r.QueryDate,
            })
            .IncludeProperties(r => new { r.BuyingPrice, r.SellingPrice });
    }
}
