using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantCoinPremiumConfiguration : IEntityTypeConfiguration<TenantCoinPremium>
{
    public void Configure(EntityTypeBuilder<TenantCoinPremium> builder)
    {
        builder.HasIndex(p => new { p.TenantId, p.GoldCoinId }).IsUnique();

        // precision(6,2): a percentage, and signed — shops buy under melt as readily as they sell
        // over it.
        builder.Property(p => p.BuyPremiumPercent).HasPrecision(6, 2);
        builder.Property(p => p.SellPremiumPercent).HasPrecision(6, 2);

        // Restrict: a coin that any tenant has priced cannot be deleted out from under it.
        builder
            .HasOne(p => p.GoldCoin)
            .WithMany()
            .HasForeignKey(p => p.GoldCoinId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
