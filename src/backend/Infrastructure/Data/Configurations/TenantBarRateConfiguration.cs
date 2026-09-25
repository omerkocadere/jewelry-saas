using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantBarRateConfiguration : IEntityTypeConfiguration<TenantBarRate>
{
    public void Configure(EntityTypeBuilder<TenantBarRate> builder)
    {
        // One çarpan per hallmark per tenant — the row IS the override, so its key is what it
        // overrides. The hallmark alone tells gold from silver: a bar exists at 14K/22K/24K and at 999
        // and nowhere else, so no metal column is needed to keep the four apart.
        builder.HasIndex(r => new { r.TenantId, r.Purity }).IsUnique();

        // precision(6,4): a fineness coefficient, sharing TenantScrapRate.PureFineness's scale because
        // it is the same kind of figure read off the same board. A third scale would be a rounding
        // difference between what the shop counts a gram of bar as and what it counts a gram of hurda as.
        builder.Property(r => r.BuyFineness).HasPrecision(6, 4);
        builder.Property(r => r.SellFineness).HasPrecision(6, 4);
        builder.Property(r => r.PureFineness).HasPrecision(6, 4);

        // NOTE: no standalone TenantId index. EntityIndexConventions skips it when a non-filtered
        // composite already leads with TenantId, which the unique index above does — it serves a bare
        // WHERE TenantId = @t as a left prefix, so a second index would be write cost for no read.
    }
}
