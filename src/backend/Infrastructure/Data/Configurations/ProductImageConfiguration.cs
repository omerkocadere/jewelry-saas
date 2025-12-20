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
        // Table name (default: ProductImages)
        builder.ToTable("ProductImages");

        // Primary key (inherited from FullAuditableEntity<int>)
        builder.HasKey(pi => pi.Id);

        // ImageKey: Required, max 500 chars, unique index
        // Stored WITHOUT extension: "123/products/456/abc123-def456-ghi789"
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
        // DeleteBehavior.Cascade: Remove images when product deleted
        builder.HasOne(pi => pi.Product).WithMany(p => p.Images).HasForeignKey(pi => pi.ProductId);

        // Audit fields (inherited from FullAuditableEntity<int>)
        // Created, CreatedBy, LastModified, LastModifiedBy, IsDeleted, DeletedAt, DeletedBy configured automatically

        builder.HasQueryFilter(pi => !pi.Product.IsDeleted);
    }
}
