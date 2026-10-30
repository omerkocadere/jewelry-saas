using KuyumSmart.Domain.Products;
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

        // A photo carries its piece's tenant and is held to it by the pair: the database refuses one under another
        // tenant's piece. Optional at the EF model level only: the piece carries the soft-delete filter, and an
        // optional relationship keeps an Include from the photo a LEFT JOIN, so a binned piece's photo is not
        // dropped. Both columns stay NOT NULL. → docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md
        builder
            .HasOne(pi => pi.Product)
            .WithMany(p => p.Images)
            .HasForeignKey(pi => new { pi.TenantId, pi.ProductId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .IsRequired(false);
    }
}
