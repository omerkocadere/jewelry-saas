using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantCoinMarginConfiguration : IEntityTypeConfiguration<TenantCoinMargin>
{
    public void Configure(EntityTypeBuilder<TenantCoinMargin> builder)
    {
        builder.HasIndex(m => new { m.TenantId, m.GoldCoinId }).IsUnique();

        // precision(6,2): a percentage. Non-negative on both sides — each column already says which
        // direction it widens the spread, so a sign would be a second, contradictory answer.
        builder.Property(m => m.BuyMarginPercent).HasPrecision(6, 2);
        builder.Property(m => m.SellMarginPercent).HasPrecision(6, 2);

        // Restrict: a coin that any tenant has priced cannot be deleted out from under it.
        builder
            .HasOne(m => m.GoldCoin)
            .WithMany()
            .HasForeignKey(m => m.GoldCoinId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
