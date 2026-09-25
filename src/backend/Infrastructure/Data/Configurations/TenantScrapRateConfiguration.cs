using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantScrapRateConfiguration : IEntityTypeConfiguration<TenantScrapRate>
{
    public void Configure(EntityTypeBuilder<TenantScrapRate> builder)
    {
        // One rate per purity per tenant — the row IS the override, so its key is what it overrides.
        builder.HasIndex(r => new { r.TenantId, r.Purity }).IsUnique();

        // precision(6,4): a fineness coefficient — 0.8900. Four decimals because milyem is quoted to
        // the thousandth and shops do use half-milyem steps.
        builder.Property(r => r.BuyFineness).HasPrecision(6, 4);
        builder.Property(r => r.SellFineness).HasPrecision(6, 4);

        // The has milyem shares their precision: it is the same kind of figure read off the same
        // board, and a third scale here would be a rounding difference between what the shop pays for
        // metal and what it counts the metal as.
        builder.Property(r => r.PureFineness).HasPrecision(6, 4);

        // NOTE: the standalone TenantId index is added automatically by EntityIndexConventions.
    }
}
