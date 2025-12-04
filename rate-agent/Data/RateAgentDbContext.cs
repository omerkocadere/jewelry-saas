using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.RateAgent.Data;

public class RateAgentDbContext : DbContext
{
    public RateAgentDbContext(DbContextOptions<RateAgentDbContext> options)
        : base(options)
    {
    }

    public DbSet<Rate> Rates { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Rate>(entity =>
        {
            entity.ToTable("Rates");

            entity.HasKey(e => e.Id);

            // Kolon yapılandırmaları
            entity.Property(e => e.Source)
                .HasMaxLength(50)
                .IsRequired(false); // Nullable

            entity.Property(e => e.CurrencyCode)
                .IsRequired()
                .HasMaxLength(3)
                .IsFixedLength(); // nchar(3)

            entity.Property(e => e.CurrencyName)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(e => e.BuyingPrice)
                .HasColumnType("decimal(18,4)")
                .IsRequired();

            entity.Property(e => e.SellingPrice)
                .HasColumnType("decimal(18,4)")
                .IsRequired();

            entity.Property(e => e.RateDate)
                .HasColumnType("datetimeoffset(7)")
                .IsRequired();

            entity.Property(e => e.QueryDate)
                .HasColumnType("datetimeoffset(7)")
                .IsRequired();

            // Not: Index'ler mevcut SQL Server tablosunda zaten tanımlı olmalı
            // EF Core sadece mapping yapıyor, tablo yapısına müdahale etmiyor
        });
    }
}

