using Microsoft.EntityFrameworkCore;
using RateAgent.Models;

namespace RateAgent.Data;

/// <summary>
/// Database context for RateAgent.
/// Maps to existing KuyumSmart.dbo.ExchangeRates table.
/// </summary>
public class RateAgentDbContext(DbContextOptions<RateAgentDbContext> options) : DbContext(options)
{
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ExchangeRate>(entity =>
        {
            entity.Property(e => e.BuyingPrice).HasPrecision(18, 4);
            entity.Property(e => e.SellingPrice).HasPrecision(18, 4);

            // Store enum as string (e.g., "XAU_TRY" instead of 1)
            entity.Property(e => e.CurrencyCode).HasConversion<string>();
        });
    }
}
