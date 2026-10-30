using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantGoldRateConfiguration : IEntityTypeConfiguration<TenantGoldRate>
{
    public void Configure(EntityTypeBuilder<TenantGoldRate> builder)
    {
        // One rate per karat per tenant — the row IS the override, so its key is what it overrides.
        builder.HasIndex(r => new { r.TenantId, r.Purity }).IsUnique();

        // precision(6,4): a fineness coefficient — 0.8900. The screen and its validator take whole milyem
        // (three decimals); the fourth stays in the column, which predates that rule.
        builder.Property(r => r.BuyFineness).HasPrecision(6, 4);
        builder.Property(r => r.SellFineness).HasPrecision(6, 4);

        // The has milyem shares their precision: it is the same kind of figure read off the same
        // board, and a third scale here would be a rounding difference between what the tenant pays for
        // metal and what it counts the metal as.
        builder.Property(r => r.PureFineness).HasPrecision(6, 4);

        // NOTE: the standalone TenantId index is added automatically by EntityIndexConventions.
    }
}
