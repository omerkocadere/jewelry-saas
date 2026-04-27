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

        // Mark the relationship optional at the EF model level so Product's SoftDelete +
        // TenantFilter query filters do not trigger
        // PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning. The FK column
        // remains NOT NULL in the database via the non-nullable C# property; this only changes
        // how EF reasons about query shape (LEFT JOIN instead of INNER JOIN on Include).
        // Reference: https://learn.microsoft.com/ef/core/querying/filters#query-filters-and-required-navigations
        builder.HasOne(pi => pi.Product).WithMany(p => p.Images).IsRequired(false);
    }
}
