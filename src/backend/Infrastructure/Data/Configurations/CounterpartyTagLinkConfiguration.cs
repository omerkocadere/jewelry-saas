using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CounterpartyTagLinkConfiguration : IEntityTypeConfiguration<CounterpartyTagLink>
{
    public void Configure(EntityTypeBuilder<CounterpartyTagLink> builder)
    {
        builder.HasKey(l => new { l.CounterpartyId, l.CounterpartyTagId });

        // Filtering a customer list by tag reads this way round.
        builder.HasIndex(l => l.CounterpartyTagId);

        // A link carries one tenant, held by the pair to the customer and to the tag alike: a tag cannot be put on
        // another tenant's customer. Optional at the EF model level only: both ends carry the soft-delete filter, and
        // an optional relationship keeps an Include from the link a LEFT JOIN, so the links of a deleted card or tag
        // are not dropped. The columns stay NOT NULL. → docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md
        builder
            .HasOne(l => l.Counterparty)
            .WithMany(c => c.TagLinks)
            .HasForeignKey(l => new { l.TenantId, l.CounterpartyId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne(l => l.Tag)
            .WithMany(t => t.Links)
            .HasForeignKey(l => new { l.TenantId, l.CounterpartyTagId })
            .HasPrincipalKey(t => new { t.TenantId, t.Id })
            .IsRequired(false);
    }
}
