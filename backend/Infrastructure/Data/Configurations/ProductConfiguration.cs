using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        // Map Id property to UrunId column in database
        builder.Property(p => p.Id).HasColumnName("UrunId").ValueGeneratedOnAdd();

        // String properties
        builder.Property(p => p.Kod).HasMaxLength(100).IsRequired();

        builder.Property(p => p.Ayar).HasMaxLength(50).IsRequired();

        builder.Property(p => p.Kategori).HasMaxLength(100).IsRequired();

        builder.Property(p => p.Fotograf).HasMaxLength(500);

        builder.Property(p => p.ShortCode).HasMaxLength(50);

        builder.Property(p => p.Musteri).HasMaxLength(200);

        // Decimal properties with precision
        builder.Property(p => p.GR).HasPrecision(18, 3);

        builder.Property(p => p.Has).HasPrecision(18, 3);

        builder.Property(p => p.Fiyat).HasPrecision(18, 2);

        // Indexes for performance (TenantId and IsDeleted added dynamically)
        builder.HasIndex(p => p.Kod);
        builder.HasIndex(p => p.ShortCode);
        builder.HasIndex(p => p.StoreId);

        // Configure Tenant relationship (denormalized for query performance)
        builder.HasOne(p => p.Tenant).WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade
    }
}
