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

        // The link row carries no TenantId of its own, so it gets no global filter — both ends do.
        // Marking the relationships optional at the model level suppresses the EF startup warning
        // about mismatched filters without any schema change (same call as TransferRequestItem).
        builder.HasOne(l => l.Counterparty).WithMany(c => c.TagLinks).HasForeignKey(l => l.CounterpartyId).IsRequired(false);
        builder.HasOne(l => l.Tag).WithMany(t => t.Links).HasForeignKey(l => l.CounterpartyTagId).IsRequired(false);
    }
}
