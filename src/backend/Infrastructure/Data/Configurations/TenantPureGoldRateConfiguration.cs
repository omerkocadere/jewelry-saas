using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantPureGoldRateConfiguration : IEntityTypeConfiguration<TenantPureGoldRate>
{
    public void Configure(EntityTypeBuilder<TenantPureGoldRate> builder)
    {
        // One has line per tenant — the row IS the override, and there is only one thing it overrides.
        builder.HasIndex(r => r.TenantId).IsUnique();

        // precision(6,4): a milyem, at the scale TenantGoldRate keeps its own — the has line and the gram
        // line sit side by side on a board, and a third scale would be a rounding difference between them.
        builder.Property(r => r.BuyFineness).HasPrecision(6, 4);
        builder.Property(r => r.SellFineness).HasPrecision(6, 4);
    }
}
