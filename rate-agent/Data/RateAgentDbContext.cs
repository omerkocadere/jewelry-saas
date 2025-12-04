using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.RateAgent.Data;

public class RateAgentDbContext : DbContext
{
    public RateAgentDbContext(DbContextOptions<RateAgentDbContext> options)
        : base(options)
    {
    }

    public DbSet<ExchangeRate> ExchangeRates { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ExchangeRate>(entity =>
        {
            entity.ToTable("ExchangeRates");

            entity.HasKey(e => e.Id);

            // Kolon yapılandırmaları
            entity.Property(e => e.Provider)
                .IsRequired();

            entity.Property(e => e.CurrencyCode)
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(e => e.BuyingPrice)
                .HasColumnType("decimal(18,6)")
                .IsRequired();

            entity.Property(e => e.SellingPrice)
                .HasColumnType("decimal(18,6)")
                .IsRequired();

            entity.Property(e => e.RateDate)
                .HasColumnType("datetimeoffset")
                .IsRequired();

            entity.Property(e => e.QueryDate)
                .HasColumnType("datetimeoffset")
                .IsRequired();

            // Not: Index'ler mevcut SQL Server tablosunda zaten tanımlı
            // IX_ExchangeRates_CurrencyCode_QueryDate
            // IX_ExchangeRates_Provider_CurrencyCode_QueryDate
        });
    }
}

