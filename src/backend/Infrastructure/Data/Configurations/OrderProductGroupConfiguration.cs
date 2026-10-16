using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderProductGroupConfiguration : IEntityTypeConfiguration<OrderProductGroup>
{
    public void Configure(EntityTypeBuilder<OrderProductGroup> builder)
    {
        builder.Property(g => g.Name).HasMaxLength(OrderProductGroup.NameMaxLength);

        builder.HasOne<OrderProductKind>().WithMany().HasForeignKey(g => g.KindId).OnDelete(DeleteBehavior.Restrict);

        builder
            .HasIndex(g => new
            {
                g.TenantId,
                g.KindId,
                g.Name,
            })
            .IsUnique();
    }
}
