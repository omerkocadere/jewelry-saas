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

        // Standalone index for snapshot window filter (WHERE QueryDate >= cutoff).
        // QueryDate is the third key on the composite index below, so a range predicate
        // alone can't use that index as a seek. Included columns avoid heap lookups.
        builder
            .HasIndex(r => r.QueryDate)
            .IncludeProperties(r => new
            {
                r.Provider,
                r.CurrencyCode,
                r.BuyingPrice,
                r.SellingPrice,
            });

        // Composite covering index for ROW_NUMBER() OVER (PARTITION BY Provider, CurrencyCode ORDER BY QueryDate DESC).
        // Column order matches PARTITION BY + ORDER BY so SQL Server uses index seek
        // with row-goal early termination (top-N-per-partition without a full table scan).
        builder
            .HasIndex(r => new
            {
                r.Provider,
                r.CurrencyCode,
                r.QueryDate,
            })
            .IncludeProperties(r => new { r.BuyingPrice, r.SellingPrice });

        // The last-known read: WHERE CurrencyCode = @code ORDER BY QueryDate DESC, Id DESC, TOP 1 —
        // see ExchangeRateService.GetLastKnownMetalGramRateAsync. It names no Provider, so the
        // composite above cannot seek for it: Provider leads that key, and a scan over a table that
        // grows by a row per pair per poll is what a screen open during an outage would pay for. Every
        // screen that asks this is one somebody is standing in front of with a customer waiting.
        //
        // (CurrencyCode, QueryDate) ascending, scanned backwards from the end of the code's own range,
        // is exactly QueryDate DESC then — via the clustered key SQL Server carries at the leaf — Id
        // DESC, which is the tiebreak the query asks for and RateStore.LoadAsync uses for the same
        // reason. BuyingPrice is included because the projection reads it and the predicate filters on
        // it; SellingPrice is not, since this read never looks at it.
        builder.HasIndex(r => new { r.CurrencyCode, r.QueryDate }).IncludeProperties(r => r.BuyingPrice);
    }
}
