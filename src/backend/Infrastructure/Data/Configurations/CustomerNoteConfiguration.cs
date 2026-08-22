using KuyumSmart.Domain.Customers;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CustomerNoteConfiguration : IEntityTypeConfiguration<CustomerNote>
{
    public void Configure(EntityTypeBuilder<CustomerNote> builder)
    {
        builder.Property(n => n.Body).HasMaxLength(2000);

        // The notes tab reads newest-first for one customer; index-ordered Top-N.
        builder.HasIndex(n => new { n.CustomerId, n.Created });
    }
}
