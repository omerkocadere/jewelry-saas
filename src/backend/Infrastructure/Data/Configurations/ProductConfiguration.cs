using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(p => p.Code).HasMaxLength(20).IsRequired();

        // PricingMode: stored as int (0=GramBased (weight-based), 1=FixedCost); defaults to GramBased for all existing rows
        builder.Property(p => p.PricingMode).HasConversion<int>().HasDefaultValue(PricingMode.GramBased).IsRequired();

        // MetalType: stored as int (0=Gold, 1=Silver); defaults to Gold for all existing rows
        builder.Property(p => p.MetalType).HasConversion<int>().HasDefaultValue(MetalType.Gold).IsRequired();

        // Purity is Karat enum, stored as int; gold karats: 8,10,14,18,22,24; silver ayar: 800,835,925,999
        // Karat.None (0) sentinel is used for FixedCost products instead of null.
        builder.Property(p => p.Purity).HasConversion<int>().IsRequired(true).HasDefaultValue(Karat.None);

        // GrossWeight: physical scale weight, shown on labels (tartı ağırlığı)
        // precision(9,3): up to 999,999.999 g — 6 integer + 3 decimal digits
        builder.Property(p => p.GrossWeight).HasPrecision(9, 3).IsRequired(false);

        // NetWeight: used in all price / purity calculations
        builder.Property(p => p.NetWeight).HasPrecision(9, 3).IsRequired(false);

        // Workmanship: dimensionless workmanship coefficient (işçilik katsayısı) added on top of the fineness coefficient for the selected karat.
        // precision(8,3): up to 99999.999 — 5 integer + 3 decimal digits (domain rule: [0, 100), validated in application layer)
        // NOTE: The 5 integer digits (ceiling = 99,999) are intentionally wider than the domain rule requires.
        // EF Core 10 infers the SQL parameter type for goldParam/silverParam from the adjacent Workmanship column
        // precision in the price-sort expression tree. The wider precision currently prevents an arithmetic
        // overflow for gold rates up to ~99,999 TRY/gram (~12× today's rate). If this column's precision is
        // ever tightened back to decimal(5,3), the overflow will recur in GetProductsQuery price sorting.
        builder.Property(p => p.Workmanship).HasPrecision(8, 3).IsRequired(false);

        // FixedCost: cost basis in FixedCostCurrency (maliyet fiyatı); null in weight-based (GramBased) mode
        builder.Property(p => p.FixedCost).HasPrecision(18, 2).IsRequired(false);

        // FixedCostCurrency: currency of FixedCost, copied from tenant at creation; DisplayCurrency.None (0) in GramBased mode
        builder
            .Property(p => p.FixedCostCurrency)
            .HasConversion<int>()
            .IsRequired(true)
            .HasDefaultValue(DisplayCurrency.None);

        // FixedCostInfo is a computed domain property backed by FixedCost + FixedCostCurrency — not a column.
        builder.Ignore(p => p.FixedCostInfo);

        // ProfitMargin: percentage (e.g., 15.00 for 15%), 2 decimal precision
        // precision(6,2): up to 9999.99 — 4 integer + 2 decimal digits (validator: [0, 10000))
        builder.Property(p => p.ProfitMargin).HasPrecision(6, 2).IsRequired();

        builder.Property(p => p.ShortCode).HasMaxLength(50);
        builder.Property(p => p.CustomBarcode).HasMaxLength(50);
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
        // Nullable: null means ShortCode has not been assigned yet (two-phase insert in CreateProductCommand).
        // Unique + filtered: excludes NULLs so unassigned products don't collide.
        // HasFilter raw SQL is unavoidable in EF Core — there is no strongly-typed expression API.
        builder.HasIndex(p => p.ShortCode).IsUnique().HasFilter("[ShortCode] IS NOT NULL AND [IsDeleted] = 0");

        // CustomBarcode: legacy/external barcode lookup within a tenant.
        // Nullable: null means no legacy barcode assigned.
        // Unique per tenant + filtered: excludes NULLs so unassigned products don't collide.
        builder
            .HasIndex(p => new { p.TenantId, p.CustomBarcode })
            .IsUnique()
            .HasFilter("[CustomBarcode] IS NOT NULL AND [IsDeleted] = 0");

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
