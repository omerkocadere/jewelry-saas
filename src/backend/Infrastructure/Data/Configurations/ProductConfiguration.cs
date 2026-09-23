using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(p => p.Code).HasMaxLength(ProductCodeRules.MaxLength);

        // PricingMode: defaults to GramBased for all existing rows
        builder.Property(p => p.PricingMode).HasDefaultValue(PricingMode.GramBased);

        // MetalType: nullable — null for FixedCost products, Gold or Silver for GramBased

        // Purity is Karat enum; gold karats: 8,10,14,18,22,24; silver ayar: 800,835,925,999
        // Null for FixedCost products.

        // GrossWeight: physical scale weight, shown on labels (tartı ağırlığı)
        // precision(9,2): up to 9,999,999.99 g — 7 integer + 2 decimal digits
        builder.Property(p => p.GrossWeight).HasPrecision(9, 2);

        // NetWeight: used in all price / purity calculations
        builder.Property(p => p.NetWeight).HasPrecision(9, 2);

        // Workmanship: dimensionless workmanship coefficient (işçilik katsayısı) added on top of the fineness coefficient for the selected karat.
        // precision(8,3): up to 99999.999 — 5 integer + 3 decimal digits (domain rule: [0, 100), validated in application layer)
        // NOTE: The 5 integer digits (ceiling = 99,999) are intentionally wider than the domain rule requires.
        // EF Core 10 infers the SQL parameter type for goldParam/silverParam from the adjacent Workmanship column
        // precision in the price-sort expression tree. The wider precision currently prevents an arithmetic
        // overflow for gold rates up to ~99,999 TRY/gram (~12× today's rate). If this column's precision is
        // ever tightened back to decimal(5,3), the overflow will recur in GetProductsQuery price sorting.
        builder.Property(p => p.Workmanship).HasPrecision(8, 3);

        // FixedCost: cost basis in FixedCostCurrency (maliyet fiyatı); null in weight-based (GramBased) mode

        // FixedCostCurrency: currency of FixedCost, copied from tenant at creation; null in GramBased mode
        builder.Property(p => p.FixedCostCurrency).IsRequired(false);

        // FixedCostInfo is a computed domain property backed by FixedCost + FixedCostCurrency — not a column.
        builder.Ignore(p => p.FixedCostInfo);

        // ProfitMargin: percentage (e.g., 15.00 for 15%), 2 decimal precision
        // precision(6,2): up to 9999.99 — 4 integer + 2 decimal digits (validator: [0, 10000))
        builder.Property(p => p.ProfitMargin).HasPrecision(6, 2);

        builder.Property(p => p.CustomBarcode).HasMaxLength(50);
        builder.Property(p => p.ProductName).HasMaxLength(200);
        builder.Property(p => p.Description).HasMaxLength(500);

        // State mapped from ProductState enum (Draft=0, Active=1, Archived=2)
        builder.Property(p => p.State).HasDefaultValue(ProductState.Draft);

        builder.Property(p => p.IsPublic).HasDefaultValue(true);

        // Unique constraint on TenantId + Code to prevent duplicates within a tenant
        builder.HasIndex(p => new { p.TenantId, p.Code }).IsUnique();

        // Code standalone index for superadmin search (queries without TenantId filter)
        builder.HasIndex(p => p.Code);

        // ShortCode: For public URL lookup (https://kuyumsmart.com/p/{ShortCode})
        // Nullable: null during the two-phase insert before the encoded value is written back.
        // Unique + filtered: excludes null (unassigned) and soft-deleted rows.
        // HasFilter raw SQL is unavoidable in EF Core — there is no strongly-typed expression API.
        builder.Property(p => p.ShortCode).HasMaxLength(50);
        builder.HasIndex(p => p.ShortCode).IsUnique().HasFilter("[ShortCode] IS NOT NULL AND [IsDeleted] = 0");

        // CustomBarcode: legacy/external barcode lookup within a tenant.
        // Nullable: null means no legacy barcode assigned.
        // Unique per tenant + filtered: excludes NULLs so unassigned products don't collide.
        builder
            .HasIndex(p => new { p.TenantId, p.CustomBarcode })
            .IsUnique()
            .HasFilter("[CustomBarcode] IS NOT NULL AND [IsDeleted] = 0");

        // ProductName: filtered composite index for tenant-scoped partial-match search.
        // Contains() translates to LIKE '%…%'; the TenantId prefix allows SQL Server to narrow
        // the scan to one tenant's rows before scanning ProductName values.
        // Filtered on [ProductName] IS NOT NULL to keep the index compact (matches the query predicate).
        builder.HasIndex(p => new { p.TenantId, p.ProductName }).HasFilter("[ProductName] IS NOT NULL");

        // Composite indexes for common query patterns:
        // - List products by store within tenant
        // - List products by category within tenant
        builder.HasIndex(p => new { p.TenantId, p.StoreId });
        builder.HasIndex(p => new { p.TenantId, p.CategoryId });

        // TrashedAt index for deleted products query (GetDeletedProductsQuery)
        // Supports: WHERE TrashedAt > cutoffDate ORDER BY TrashedAt DESC
        // NOTE: Single-column indexes support both ASC and DESC scans efficiently (reverse scan)
        builder.HasIndex(p => p.TrashedAt);

        // MeasurementValue: ring size, necklace length, bracelet width or diameter — meaning depends on Category.MeasurementType.
        // precision(5,2): up to 999.99 (enough for all expected jewelry measurement ranges)
        builder.Property(p => p.MeasurementValue).HasPrecision(5, 2);

        // Composite index for tenant-scoped exact-match filter (productList measurementValue filter).
        // Filtered to exclude NULLs — categories with MeasurementType=None never have a value.
        builder.HasIndex(p => new { p.TenantId, p.MeasurementValue }).HasFilter("[MeasurementValue] IS NOT NULL");

        // ============================================================
        // Audit trail indexes — ApplyBaseProductFilters in ProductQueryExtensions.cs
        // exposes Created/CreatedBy/LastModified/LastModifiedBy as filterable fields.
        //
        // Dual-pattern for Created and LastModified:
        //   (TenantId, X) — tenant users + SuperAdmin scoped to one tenant via filter.TenantId
        //   (X) standalone — SuperAdmin cross-tenant date range (e.g. "who added last across all stores?")
        //
        // All four get both compound and standalone:
        //   (TenantId, X) — tenant users + SuperAdmin scoped to one tenant via filter.TenantId
        //   (X) standalone — SuperAdmin cross-tenant (e.g. "show all products created by userId X"
        //                    or "what was modified platform-wide last week?"). The SQL engine cannot
        //                    use (TenantId, X) for a query that omits TenantId — standalone is required.
        // ============================================================
        // (TenantId, Created) also carries the dashboard's daily intake series, which groups on the
        // creation date and sums each piece's has — (milyem + işçilik) × net gram — so it includes every
        // column that figure reads, Workmanship among them. Measured on the test database: the intake
        // aggregation cost 286 logical reads (a full clustered scan) with a bare key and 26 when it only
        // had to count. The INCLUDE is what lets it do both at once.
        // Unfiltered, unlike the SoldAt index: every product has a Created, so there is no subset to
        // narrow to.
        builder
            .HasIndex(p => new { p.TenantId, p.Created })
            .IncludeProperties(p => new
            {
                p.IsDeleted,
                p.StoreId,
                p.PricingMode,
                p.MetalType,
                p.Purity,
                p.NetWeight,
                p.Workmanship,
            });

        builder.HasIndex(p => p.Created);
        builder.HasIndex(p => new { p.TenantId, p.CreatedBy });
        builder.HasIndex(p => p.CreatedBy);
        builder.HasIndex(p => new { p.TenantId, p.LastModified });
        builder.HasIndex(p => p.LastModified);
        builder.HasIndex(p => new { p.TenantId, p.LastModifiedBy });
        builder.HasIndex(p => p.LastModifiedBy);

        // ============================================================
        // The sale stamp — written by every door a piece leaves the shelf by (Product.MarkSold).
        // Indexed for tenant-scoped reports and the "filter by seller" UI in the product list.
        // ============================================================
        builder.Property(p => p.SoldCurrencyCode).IsRequired(false);
        builder.Property(p => p.SoldByUserFullName).HasMaxLength(200);

        // (12, 3) like every other computed fine-metal figure — SaleDocument.PureGoldOut is the
        // reference. Not the (9, 2) of a weighed gram: nobody weighed this, it is a product of a
        // weight and a fineness, and the module rounds has to three places.
        builder.Property(p => p.SoldFineValue).HasPrecision(12, 3);

        // FK to ApplicationUser. SetNull on delete: a user removal must not orphan the sale record;
        // the denormalised SoldByUserFullName preserves the historical seller name regardless.
        builder
            .HasOne<Identity.ApplicationUser>()
            .WithMany()
            .HasForeignKey(p => p.SoldByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        // Covering, and filtered to sold rows. Every sales-report aggregation seeks this index and
        // then needs the same handful of columns; without the INCLUDE list the optimizer decides the
        // key lookups cost more than reading the table and scans the clustered index instead.
        // Measured against the test database (4301 products / 1621 sold): the report's projection
        // cost 286 logical reads — exactly the 284 pages of Products — and the sales report pays
        // that once per aggregation. The covering leaf is ~93 bytes/row over the sold rows only,
        // about 19 pages.
        //
        // SoldFineValue is on the list because the report's measure is read from it — a sold row that
        // had to be fetched from the clustered index for its has would give the index back nothing.
        //
        // The filter is safe because every consumer's predicate is `SoldAt >= x`, and SQL's
        // `NULL >= x` is UNKNOWN — a query that can see a row through this index has already
        // excluded the nulls. Keeping never-sold rows out matters: they are the ones being written
        // all day during stock entry, and they would otherwise pay for an index no read of theirs
        // can use.
        builder
            .HasIndex(p => new { p.TenantId, p.SoldAt })
            .IncludeProperties(p => new
            {
                p.IsDeleted,
                p.PricingMode,
                p.MetalType,
                p.Purity,
                p.NetWeight,
                p.CategoryId,
                p.StoreId,
                p.SoldByUserId,
                p.SoldByUserFullName,
                p.SoldFineValue,
                p.Created,
            })
            .HasFilter("[SoldAt] IS NOT NULL");

        builder.HasIndex(p => new { p.TenantId, p.SoldByUserId });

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
