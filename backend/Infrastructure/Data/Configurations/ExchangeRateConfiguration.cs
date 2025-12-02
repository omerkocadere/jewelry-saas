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

        // CurrencyCode - stored as int (enum)
        builder.Property(r => r.CurrencyCode).IsRequired();

        // Provider - stored as int (enum)
        builder.Property(r => r.Provider).IsRequired();

        // Decimal properties with precision (18, 6)
        builder.Property(r => r.BuyingPrice).HasPrecision(18, 6).IsRequired();
        builder.Property(r => r.SellingPrice).HasPrecision(18, 6).IsRequired();

        // DateTimeOffset properties
        builder.Property(r => r.RateDate).IsRequired();
        builder.Property(r => r.QueryDate).IsRequired();

        // Indexes for common queries
        builder.HasIndex(r => r.CurrencyCode);
        builder.HasIndex(r => r.Provider);
        builder.HasIndex(r => r.RateDate);
        builder.HasIndex(r => r.QueryDate);

        // Composite index for common query pattern
        builder.HasIndex(r => new
        {
            r.CurrencyCode,
            r.Provider,
            r.RateDate,
        });
    }
}
