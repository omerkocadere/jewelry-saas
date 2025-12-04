using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        builder.ToTable("ExchangeRates");

        // Primary key - Identity column
        builder.Property(r => r.Id).ValueGeneratedOnAdd();

        // CurrencyCode - stored as string for readability (e.g., "XAU_TRY")
        builder.Property(r => r.CurrencyCode).HasConversion<string>().HasMaxLength(10).IsRequired();

        // Provider - stored as int (enum)
        builder.Property(r => r.Provider).IsRequired();

        // Decimal properties with precision (18, 6)
        builder.Property(r => r.BuyingPrice).HasPrecision(18, 6).IsRequired();
        builder.Property(r => r.SellingPrice).HasPrecision(18, 6).IsRequired();

        // DateTimeOffset properties
        builder.Property(r => r.RateDate).IsRequired();
        builder.Property(r => r.QueryDate).IsRequired();

        // Composite index for GetLatestRateAsync query pattern:
        // WHERE Provider = @p AND CurrencyCode = @c ORDER BY QueryDate DESC
        // Column order matters: equality filters first, then sort column
        builder.HasIndex(r => new
        {
            r.Provider,
            r.CurrencyCode,
            r.QueryDate,
        });

        // Individual index for potential CurrencyCode-only queries
        builder.HasIndex(r => new { r.CurrencyCode, r.QueryDate });
    }
}
