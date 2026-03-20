using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(p => p.Code).HasMaxLength(20).IsRequired();

        // Purity is Karat enum, stored as int (8, 10, 14, 18, 22, 24)
        builder.Property(p => p.Purity).HasConversion<int>().IsRequired();

        // GrossWeight: physical scale weight, shown on labels (tartı ağırlığı)
        // precision(9,3): up to 999,999.999 g — 6 integer + 3 decimal digits
        builder.Property(p => p.GrossWeight).HasPrecision(9, 3);

        // NetWeight: used in all price / purity calculations
        builder.Property(p => p.NetWeight).HasPrecision(9, 3);

        // Workmanship: dimensionless workmanship coefficient (işçilik katsayısı) added on top of the fineness coefficient for the selected karat.
        // precision(5,3): up to 99.999 — 2 integer + 3 decimal digits (domain rule: [0, 100))
        builder.Property(p => p.Workmanship).HasPrecision(5, 3).IsRequired();

        // ProfitMargin: percentage (e.g., 15.00 for 15%), 2 decimal precision
        // precision(6,2): up to 9999.99 — 4 integer + 2 decimal digits (validator: [0, 10000))
        builder.Property(p => p.ProfitMargin).HasPrecision(6, 2).IsRequired();

        builder.Property(p => p.ShortCode).HasMaxLength(50);
        builder.Property(p => p.Description).HasMaxLength(500);

        // State (int) mapped from ProductState enum (Draft=0, Active=1, Archived=2)
        builder.Property(p => p.State).HasConversion<int>().IsRequired().HasDefaultValue(ProductState.Draft);

        // IsPublic (bit) for public access authorization
        builder.Property(p => p.IsPublic).IsRequired().HasDefaultValue(true);

        // Indexes for performance
        // Unique constraint on TenantId + Code to prevent duplicates within a tenant
        builder.HasIndex(p => new { p.TenantId, p.Code }).IsUnique();

        // Code standalone index for superadmin search (queries without TenantId filter)
        builder.HasIndex(p => p.Code);

        // ShortCode: For public URL lookup (https://kuyumsmart.com/p/{ShortCode})
        builder.HasIndex(p => p.ShortCode);

        // Composite indexes for common query patterns:
        // - List products by store within tenant
        // - List products by category within tenant
        builder.HasIndex(p => new { p.TenantId, p.StoreId });
        builder.HasIndex(p => new { p.TenantId, p.CategoryId });

        // TrashedAt index for deleted products query (GetDeletedProductsQuery)
        // Supports: WHERE TrashedAt > cutoffDate ORDER BY TrashedAt DESC
        // NOTE: Single-column indexes support both ASC and DESC scans efficiently (reverse scan)
        builder.HasIndex(p => p.TrashedAt);

        // NOTE: TenantId standalone index is automatically added by ApplicationDbContext.ConfigureEntityIndexes()
        // NOTE: State index removed - low cardinality (3 values), not useful for index scan

        // Configure Tenant relationship (denormalized for query performance)
        builder.HasOne(p => p.Tenant).WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);

        // NOTE: Store, Category, Images relationships are configured from the other side:
        // - StoreConfiguration: Store -> Products
        // - CategoryConfiguration: Category -> Products
        // - ProductImageConfiguration: ProductImage -> Product
    }
}
