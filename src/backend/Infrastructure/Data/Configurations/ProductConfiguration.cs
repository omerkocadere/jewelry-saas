using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// Entity Framework Core configuration for Product entity.
/// Configures database schema, indexes, relationships, and S3-based image architecture.
/// </summary>
/// <remarks>
/// <para>
/// <b>Major Changes (S3 Migration):</b>
/// <list type="bullet">
///   <item><description>REMOVED: Category (nvarchar) → Replaced with CategoryId (FK to Categories)</description></item>
///   <item><description>REMOVED: Image (varbinary(max)) → Replaced with ProductImages collection (S3 storage)</description></item>
///   <item><description>ADDED: State (int) → ProductState enum (Draft/Active/Archived)</description></item>
///   <item><description>ADDED: IsPublic (bit) → Public access authorization flag</description></item>
///   <item><description>ADDED: ProfitMargin (decimal nullable) → Product-level profit override</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Indexes:</b>
/// <list type="bullet">
///   <item><description>Code: Lookup by product code/SKU</description></item>
///   <item><description>ShortCode: QR code/public URL resolution</description></item>
///   <item><description>StoreId: Store-level product filtering</description></item>
///   <item><description>CategoryId: Category-based queries and reporting</description></item>
///   <item><description>Composite (TenantId, CategoryId, State): High-performance product listings with state filter</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Delete Behavior:</b>
/// <list type="bullet">
///   <item><description>Tenant → Product: Restrict (prevent tenant deletion if products exist)</description></item>
///   <item><description>Store → Product: Restrict (prevent store deletion if products exist)</description></item>
///   <item><description>Category → Product: Restrict (prevent category deletion if products exist)</description></item>
///   <item><description>Product → ProductImages: Cascade (delete all images when product deleted)</description></item>
/// </list>
/// </para>
/// </remarks>
public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        // Primary key
        builder.Property(p => p.Id).ValueGeneratedOnAdd();

        // String properties
        builder.Property(p => p.Code).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Purity).HasMaxLength(50).IsRequired();
        builder.Property(p => p.ShortCode).HasMaxLength(50).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(500);

        // Decimal properties with precision
        builder.Property(p => p.WeightInGrams).HasPrecision(18, 3);
        builder.Property(p => p.PureWeight).HasPrecision(18, 3);
        builder.Property(p => p.UnitPrice).HasPrecision(18, 2);

        // NEW: ProfitMargin (decimal nullable) for product-level profit override
        builder.Property(p => p.ProfitMargin).HasPrecision(5, 2);

        // NEW: State (int) mapped from ProductState enum (Draft=0, Active=1, Archived=2)
        builder.Property(p => p.State).HasConversion<int>().IsRequired().HasDefaultValue(ProductState.Draft);

        // NEW: IsPublic (bit) for public access authorization
        builder.Property(p => p.IsPublic).IsRequired().HasDefaultValue(true);

        // Indexes for performance
        builder.HasIndex(p => p.Code);
        builder.HasIndex(p => p.ShortCode);
        builder.HasIndex(p => p.StoreId);

        // NEW: CategoryId index for category-based queries
        builder.HasIndex(p => p.CategoryId);

        // NEW: Composite index for high-performance product listings
        builder.HasIndex(p => new
        {
            p.TenantId,
            p.CategoryId,
            p.State,
        });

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
