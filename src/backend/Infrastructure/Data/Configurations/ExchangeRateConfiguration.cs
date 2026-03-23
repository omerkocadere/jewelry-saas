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

        // Composite covering index for all rate-lookup query patterns:
        //   GetLatestRateAsync:       WHERE Provider = @p AND CurrencyCode = @c ORDER BY QueryDate DESC
        //   GetHistoricalAverageAsync: WHERE Provider = @p AND CurrencyCode = @c AND QueryDate >= @cutoff
        //                              → AVG(BuyingPrice) — BuyingPrice included to avoid key lookups
        // Column order matters: equality filters first, then sort/range column.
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
