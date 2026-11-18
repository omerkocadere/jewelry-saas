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
        builder.HasOne(r => r.GoldCoin).WithMany().HasForeignKey(r => r.GoldCoinId).OnDelete(DeleteBehavior.Restrict);

        // NOTE: no standalone TenantId index. EntityIndexConventions skips it when a non-filtered
        // composite already leads with TenantId, which the unique index above does — it serves a bare
        // WHERE TenantId = @t as a left prefix, so a second index would be write cost for no read.
    }
}
