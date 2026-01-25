using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    /// <summary>
    /// Configures the ProductImage entity mapping to database table and relationships.
    /// </summary>
    /// <param name="builder">Entity type builder for fluent API configuration.</param>
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.Property(pi => pi.ImageKey).IsRequired().HasMaxLength(500);
        builder.HasIndex(pi => pi.ImageKey).IsUnique();

        // OriginalFileName: Required, max 255 chars, Unicode support (nvarchar)
        // Stores user's uploaded filename with Turkish characters: "yüzük-elmas.jpg"
        builder.Property(pi => pi.OriginalFileName).IsRequired().HasMaxLength(255);

        // DisplayOrder: int for sorting, default 0
        builder.Property(pi => pi.DisplayOrder).IsRequired().HasDefaultValue(0);

        // Composite index on (ProductId, DisplayOrder) for gallery queries
        builder.HasIndex(pi => new { pi.ProductId, pi.DisplayOrder });

        // Relationship: ProductImage -> Product (N:1)
        // FK is on this side, so relationship is configured here
        // DeleteBehavior.Cascade: Remove images when product deleted
        builder
            .HasOne(pi => pi.Product)
            .WithMany(p => p.Images)
            .HasForeignKey(pi => pi.ProductId)
            .IsRequired(false) // When a Product is soft-deleted and excluded by the global filter, this optional relationship allows ProductImage.Product to become null instead of exposing the soft-deleted Product through the navigation property.
            .OnDelete(DeleteBehavior.Cascade);

        // NOTE: Query filter not needed - global soft delete filter on Product handles this automatically
    }
}
