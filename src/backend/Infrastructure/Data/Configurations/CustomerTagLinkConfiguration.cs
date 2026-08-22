using KuyumSmart.Domain.Customers;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CustomerTagLinkConfiguration : IEntityTypeConfiguration<CustomerTagLink>
{
    public void Configure(EntityTypeBuilder<CustomerTagLink> builder)
    {
        builder.HasKey(l => new { l.CustomerId, l.CustomerTagId });

        // Filtering a customer list by tag reads this way round.
        builder.HasIndex(l => l.CustomerTagId);

        // The link row carries no TenantId of its own, so it gets no global filter — both ends do.
        // Marking the relationships optional at the model level suppresses the EF startup warning
        // about mismatched filters without any schema change (same call as TransferRequestItem).
        builder.HasOne(l => l.Customer).WithMany(c => c.TagLinks).HasForeignKey(l => l.CustomerId).IsRequired(false);
        builder.HasOne(l => l.Tag).WithMany(t => t.Links).HasForeignKey(l => l.CustomerTagId).IsRequired(false);
    }
}
