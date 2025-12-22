using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        // Primary key
        builder.Property(p => p.Id).ValueGeneratedOnAdd();

        // String properties
        builder.Property(p => p.Code).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Purity).HasMaxLength(50);
        builder.Property(p => p.WeightInGrams).HasPrecision(18, 3);
        builder.Property(p => p.PureWeight).HasPrecision(18, 3);
        builder.Property(p => p.SellingWeight).HasPrecision(18, 3);
        builder.Property(p => p.ShortCode).HasMaxLength(50);
        builder.Property(p => p.Description).HasMaxLength(500);

        // Decimal properties with precision

        // NEW: State (int) mapped from ProductState enum (Draft=0, Active=1, Archived=2)
        builder.Property(p => p.State).HasConversion<int>().IsRequired().HasDefaultValue(ProductState.Draft);

        // NEW: IsPublic (bit) for public access authorization
        builder.Property(p => p.IsPublic).IsRequired().HasDefaultValue(true);

        // Indexes for performance
        // Unique constraint on TenantId + Code to prevent duplicates within a tenant
        builder.HasIndex(p => new { p.TenantId, p.Code }).IsUnique();

        builder.HasIndex(p => p.ShortCode);
        builder.HasIndex(p => p.StoreId);
        builder.HasIndex(p => p.CategoryId); // For standalone category filtering
        builder.HasIndex(p => p.State); // For standalone state filtering

        // Performance: Index for LIKE searches on Code (critical for SearchTerm filtering)
        // Supports: WHERE Code LIKE 'ABC%' (prefix search uses index)
        builder.HasIndex(p => p.Code); // Standalone index for search performance

        // NOTE: TenantId index is automatically added by ApplicationDbContext.ConfigureEntityIndexes()

        // Configure Tenant relationship (denormalized for query performance)
        builder.HasOne(p => p.Tenant).WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Configure Store relationship
        builder.HasOne(p => p.Store).WithMany(s => s.Products).HasForeignKey(p => p.StoreId);

        // NEW: Configure Category relationship
        builder.HasOne(p => p.Category).WithMany(c => c.Products).HasForeignKey(p => p.CategoryId);

        // NEW: Configure ProductImages collection (S3-based storage)
        builder.HasMany(p => p.Images).WithOne(pi => pi.Product).HasForeignKey(pi => pi.ProductId);
    }
}
