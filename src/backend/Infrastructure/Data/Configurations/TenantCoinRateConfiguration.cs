using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantCoinRateConfiguration : IEntityTypeConfiguration<TenantCoinRate>
{
    public void Configure(EntityTypeBuilder<TenantCoinRate> builder)
    {
        // One set of multipliers per coin per tenant — the row IS the override, so its key is what it
        // overrides.
        builder.HasIndex(r => new { r.TenantId, r.GoldCoinId }).IsUnique();

        // precision(9,3): has grams per piece, matching GoldCoin.PureGoldGrams and the module's has
        // precision. A beşibirlik is 33.049, so three integer digits are not enough room to spare.
        builder.Property(r => r.PureGoldGrams).HasPrecision(9, 3);
        builder.Property(r => r.BuyPureGoldGrams).HasPrecision(9, 3);
        builder.Property(r => r.SellPureGoldGrams).HasPrecision(9, 3);

        // Restrict: a coin that any tenant has priced cannot be deleted out from under it.
        builder
            .HasOne(r => r.GoldCoin)
            .WithMany()
            .HasForeignKey(r => r.GoldCoinId)
            .OnDelete(DeleteBehavior.Restrict);

        // NOTE: the standalone TenantId index is added automatically by EntityIndexConventions.
    }
}
