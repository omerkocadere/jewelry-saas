using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.Property(pi => pi.ImageKey).HasMaxLength(500);
        builder.HasIndex(pi => pi.ImageKey).IsUnique();

        // nvarchar — supports Turkish characters in filenames (e.g., "yüzük-elmas.jpg")
        builder.Property(pi => pi.OriginalFileName).HasMaxLength(255);

        builder.Property(pi => pi.DisplayOrder).HasDefaultValue(0);

        // Composite index for gallery queries
        builder.HasIndex(pi => new { pi.ProductId, pi.DisplayOrder });

        // IsRequired(false): when Product is soft-deleted and excluded by the global filter,
        // the optional relationship allows ProductImage.Product to be null instead of
        // exposing the soft-deleted Product through the navigation property.
        builder.HasOne(pi => pi.Product).WithMany(p => p.Images).IsRequired(false).OnDelete(DeleteBehavior.Cascade);
    }
}
