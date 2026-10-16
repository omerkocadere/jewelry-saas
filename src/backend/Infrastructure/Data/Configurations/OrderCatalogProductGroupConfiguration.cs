using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderCatalogProductGroupConfiguration : IEntityTypeConfiguration<OrderCatalogProductGroup>
{
    public void Configure(EntityTypeBuilder<OrderCatalogProductGroup> builder)
    {
        builder.ToTable("OrderCatalogProductGroups");

        builder.HasKey(g => new { g.ProductId, g.GroupId });

        builder.HasOne<OrderProductGroup>().WithMany().HasForeignKey(g => g.GroupId).OnDelete(DeleteBehavior.Restrict);
    }
}
