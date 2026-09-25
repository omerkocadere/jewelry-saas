using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        // CurrencyCode stored as string for readability (e.g., "HAS_ALTIN").
        // 20 leaves headroom over the longest name (GRAM_ALTIN, ten characters): the external writer's
        // insert fails rather than truncates, so a code that outgrew the column would never get a price.
        // The writer may also still send the retired coin codes (eleven characters), which must not fail.
        builder.Property(r => r.CurrencyCode).HasConversion<string>().HasMaxLength(20);

        // 3 decimal places sufficient for metal and FX rates
        builder.Property(r => r.BuyingPrice).HasPrecision(18, 3);
        builder.Property(r => r.SellingPrice).HasPrecision(18, 3);

        // 50 leaves room for the provider's longest names — the işçilik rows run to
        // DS_GREMESE_YENI_HAS_satis at twenty-five — without inviting a free-text column.
        builder.Property(r => r.SourceSymbol).HasMaxLength(50);

        // The one index this table carries, serving both of its reads: RateStore.LoadAsync's CROSS APPLY
        // TOP (n) per (Provider, CurrencyCode), and GetLastKnownMetalGramRateAsync's TOP 1 per provider.
        // The key is their order — the clustered Id rides along as the tiebreak — so each pair is a
        // backward seek that stops after n rows.
        //
        // Covering, and it has to be: every column either read touches is here. It used to share the
        // table with (QueryDate) and (CurrencyCode, QueryDate); with RateDate and SourceSymbol left out
        // of this one, the optimizer costed the Provider-less (CurrencyCode, QueryDate) index alike and
        // took it — walking a code's whole window through a key lookup per row: 124,169 lookups and
        // ~750 ms for 140 rows, on every snapshot reload. A second index on this table is a second plan
        // to be chosen by mistake, and a second write on every feed tick; a new read gets this key
        // order and a new column goes in this INCLUDE.
        builder
            .HasIndex(r => new
            {
                r.Provider,
                r.CurrencyCode,
                r.QueryDate,
            })
            .IncludeProperties(r => new
            {
                r.BuyingPrice,
                r.SellingPrice,
                r.RateDate,
                r.SourceSymbol,
            });
    }
}
