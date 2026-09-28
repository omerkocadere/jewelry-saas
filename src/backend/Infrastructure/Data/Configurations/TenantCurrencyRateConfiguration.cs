using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantCurrencyRateConfiguration : IEntityTypeConfiguration<TenantCurrencyRate>
{
    public void Configure(EntityTypeBuilder<TenantCurrencyRate> builder)
    {
        // One spread per note per tenant — the row IS the override, so its key is what it overrides.
        builder.HasIndex(r => new { r.TenantId, r.Currency }).IsUnique();

        // precision(18,4), like every kur: a spread is quoted in kuruş, and a quarter of one is real
        // money over a wad of notes.
        builder.Property(r => r.BuyMargin).HasPrecision(18, 4);
        builder.Property(r => r.SellMargin).HasPrecision(18, 4);

        // NOTE: no standalone TenantId index. EntityIndexConventions skips it when a non-filtered
        // composite already leads with TenantId, which the unique index above does.
    }
}
