using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderCatalogProductConfiguration : IEntityTypeConfiguration<OrderCatalogProduct>
{
    public void Configure(EntityTypeBuilder<OrderCatalogProduct> builder)
    {
        builder.Property(p => p.ExternalProductId).HasMaxLength(TrackedOrder.ExternalIdMaxLength);
        builder.Property(p => p.Name).HasMaxLength(OrderCatalogProduct.NameMaxLength);
        builder.Property(p => p.ImageId).HasMaxLength(TrackedOrder.ExternalIdMaxLength);
        builder.Property(p => p.Price).HasPrecision(18, 2);
        builder.Property(p => p.PersonalizationPrompt).HasMaxLength(OrderCatalogProduct.PromptMaxLength);
        builder.Property(p => p.Aliases).HasMaxLength(OrderCatalogProduct.AliasesMaxLength);
        builder.Property(p => p.SearchKey).HasMaxLength(OrderCatalogProduct.SearchKeyMaxLength);

        // The values a product is sold in, read by the entry form whole: one JSON column.
        builder.ComplexCollection(p => p.Variants, variants => variants.ToJson());

        builder.HasOne<OrderProductKind>().WithMany().HasForeignKey(p => p.KindId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Groups).WithOne().HasForeignKey(g => g.ProductId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => new { p.TenantId, p.ExternalProductId }).IsUnique();
    }
}
