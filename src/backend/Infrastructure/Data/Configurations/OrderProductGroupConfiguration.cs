using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderProductGroupConfiguration : IEntityTypeConfiguration<OrderProductGroup>
{
    public void Configure(EntityTypeBuilder<OrderProductGroup> builder)
    {
        builder.Property(g => g.Name).HasMaxLength(OrderProductGroup.NameMaxLength);

        builder
            .HasOne<OrderProductKind>()
            .WithMany()
            .HasForeignKey(g => new { g.TenantId, g.KindId })
            .HasPrincipalKey(k => new { k.TenantId, k.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Its products' membership rows (OrderCatalogProductGroupConfiguration) carry this tenant and are held to it
        // by the pair.
        builder.HasAlternateKey(g => new { g.TenantId, g.Id });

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
