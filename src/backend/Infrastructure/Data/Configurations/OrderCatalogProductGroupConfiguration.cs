using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderCatalogProductGroupConfiguration : IEntityTypeConfiguration<OrderCatalogProductGroup>
{
    public void Configure(EntityTypeBuilder<OrderCatalogProductGroup> builder)
    {
        builder.ToTable("OrderCatalogProductGroups");

        builder.HasKey(g => new { g.ProductId, g.GroupId });

        // The product's tenant, held by the pair to the group as well: a product cannot join another tenant's group.
        builder
            .HasOne<OrderProductGroup>()
            .WithMany()
            .HasForeignKey(g => new { g.TenantId, g.GroupId })
            .HasPrincipalKey(g => new { g.TenantId, g.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
