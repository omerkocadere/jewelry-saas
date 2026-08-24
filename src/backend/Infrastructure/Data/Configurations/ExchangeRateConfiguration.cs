using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        // CurrencyCode stored as string for readability (e.g., "HAS_ALTIN").
        // 20, not 10: the coin symbols are longer — CEYREK_ESKI/GREMSE_ESKI are eleven characters, and at 10
        // the insert fails rather than truncates, so the coin would simply never get a price.
        builder.Property(r => r.CurrencyCode).HasConversion<string>().HasMaxLength(20);

        // 3 decimal places sufficient for metal and FX rates
        builder.Property(r => r.BuyingPrice).HasPrecision(18, 3);
        builder.Property(r => r.SellingPrice).HasPrecision(18, 3);

        // 50 leaves room for the provider's longest names — the işçilik rows run to
        // DS_GREMESE_YENI_HAS_satis at twenty-five — without inviting a free-text column.
        builder.Property(r => r.SourceSymbol).HasMaxLength(50);

        // Standalone index for snapshot window filter (WHERE QueryDate >= cutoff).
        // QueryDate is the third key on the composite index below, so a range predicate
        // alone can't use that index as a seek. Included columns avoid heap lookups.
        builder
            .HasIndex(r => r.QueryDate)
            .IncludeProperties(r => new
            {
                r.Provider,
                r.CurrencyCode,
                r.BuyingPrice,
                r.SellingPrice,
            });

        // Composite covering index for ROW_NUMBER() OVER (PARTITION BY Provider, CurrencyCode ORDER BY QueryDate DESC).
        // Column order matches PARTITION BY + ORDER BY so SQL Server uses index seek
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
