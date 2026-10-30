using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantFineRateConfiguration : IEntityTypeConfiguration<TenantFineRate>
{
    public void Configure(EntityTypeBuilder<TenantFineRate> builder)
    {
        // One price per metal per currency per tenant — the row IS the override, so its key is what it
        // overrides. A tenant that sets has altın in lira and nothing else leaves every other pair on the
        // feed, which is the point of keying it this finely.
        builder
            .HasIndex(r => new
            {
                r.TenantId,
                r.Metal,
                r.Currency,
            })
            .IsUnique();

        // precision(18,4): a gram rate, matching SaleDocument.PureGoldRate — the column this figure ends
        // up sealed into when a fiş is valued against it. Four decimals because a gram of fine metal in
        // dollars runs to two hundred and the cents matter.
        builder.Property(r => r.GramPrice).HasPrecision(18, 4);

        // NOTE: no standalone TenantId index. EntityIndexConventions skips it when a non-filtered
        // composite already leads with TenantId, which the unique index above does — it serves a bare
        // WHERE TenantId = @t as a left prefix, so a second index would be write cost for no read.
    }
}
