using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// Entity Framework Core configuration for ProductImage entity.
/// Configures database schema, indexes, unique constraints, and relationships for S3-based image storage.
/// </summary>
/// <remarks>
/// <para>
/// <b>Table Structure:</b>
/// <list type="bullet">
///   <item><description>ProductId: FK to Products table (int, required)</description></item>
///   <item><description>ImageKey: S3 object key WITHOUT extension (nvarchar(500), required, UNIQUE)</description></item>
///   <item><description>DisplayOrder: int for gallery sorting (default 0)</description></item>
///   <item><description>IsMainImage: bit flag for primary image designation</description></item>
///   <item><description>UNIQUE FILTERED INDEX on (ProductId, IsMainImage) WHERE IsMainImage = 1</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>S3 Key Structure:</b>
/// ImageKey is stored WITHOUT file extension to support multiple sizes:
/// <code>
/// // Database value:
/// ImageKey = "123/products/456/abc123-def456-ghi789"
///
/// // Constructed URLs:
/// Original: https://d12345.cloudfront.net/123/products/456/abc123-def456-ghi789_original.jpg
/// Medium:   https://d12345.cloudfront.net/123/products/456/abc123-def456-ghi789_medium.jpg
/// Small:    https://d12345.cloudfront.net/123/products/456/abc123-def456-ghi789_small.jpg
/// </code>
/// </para>
///
/// <para>
/// <b>Indexes:</b>
/// <list type="bullet">
///   <item><description>UNIQUE on ImageKey: Prevents duplicate S3 object references</description></item>
///   <item><description>Composite on (ProductId, DisplayOrder): Optimizes gallery ordering queries</description></item>
///   <item><description>UNIQUE FILTERED on (ProductId, IsMainImage) WHERE IsMainImage = 1: Enforces single main image per product</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Main Image Constraint Logic:</b>
/// Filtered unique index allows:
/// <list type="bullet">
///   <item><description>ONE row with IsMainImage = true per ProductId (enforced by database)</description></item>
///   <item><description>UNLIMITED rows with IsMainImage = false per ProductId (not filtered)</description></item>
/// </list>
///
/// <code>
/// -- Valid (one main image):
/// INSERT INTO ProductImages (ProductId, ImageKey, IsMainImage) VALUES (1, 'key1', 1);
/// INSERT INTO ProductImages (ProductId, ImageKey, IsMainImage) VALUES (1, 'key2', 0);
/// INSERT INTO ProductImages (ProductId, ImageKey, IsMainImage) VALUES (1, 'key3', 0);
///
/// -- Invalid (duplicate main image - constraint violation):
/// INSERT INTO ProductImages (ProductId, ImageKey, IsMainImage) VALUES (1, 'key4', 1);
/// -- SQL Server error: Violation of UNIQUE KEY constraint 'IX_ProductImages_ProductId_IsMainImage'
/// </code>
/// </para>
///
/// <para>
/// <b>Relationships:</b>
/// <list type="bullet">
///   <item><description>Product (N:1) with DeleteBehavior.Cascade: Remove images when product deleted</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Soft Delete Behavior:</b>
/// ProductImage uses soft delete (FullAuditableEntity). When deleted:
/// <list type="number">
///   <item><description>IsDeleted flag set to true, DeletedAt timestamp recorded</description></item>
///   <item><description>S3 objects remain in storage for 30-day recovery period</description></item>
///   <item><description>Global query filter auto-applies WHERE IsDeleted = 0</description></item>
///   <item><description>Background cleanup job (Checkpoint 8) permanently deletes after 30 days</description></item>
///   <item><description>Admin "Recycle Bin" UI allows restore within 30-day window</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Query Examples:</b>
/// <code>
/// // Get main image for product:
/// var mainImage = await context.ProductImages
///     .Where(img => img.ProductId == productId &amp;&amp; img.IsMainImage)
///     .FirstOrDefaultAsync();
///
/// // Get all images ordered for gallery:
/// var galleryImages = await context.ProductImages
///     .Where(img => img.ProductId == productId)
///     .OrderBy(img => img.DisplayOrder)
///     .ToArrayAsync();
/// </code>
/// </para>
/// </remarks>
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

        // DisplayOrder: int for sorting, default 0
        builder.Property(pi => pi.DisplayOrder).IsRequired().HasDefaultValue(0);

        // IsMainImage: bit flag, default false
        builder.Property(pi => pi.IsMainImage).IsRequired().HasDefaultValue(false);

        // Composite index on (ProductId, DisplayOrder) for gallery queries
        builder.HasIndex(pi => new { pi.ProductId, pi.DisplayOrder });

        // Unique filtered index on (ProductId, IsMainImage) WHERE IsMainImage = 1
        // Enforces single main image per product
        builder.HasIndex(pi => new { pi.ProductId, pi.IsMainImage }).IsUnique().HasFilter("[IsMainImage] = 1");

        // Relationship: ProductImage -> Product (N:1)
        // DeleteBehavior.Cascade: Remove images when product deleted
        builder.HasOne(pi => pi.Product).WithMany(p => p.Images).HasForeignKey(pi => pi.ProductId);

        // Audit fields (inherited from FullAuditableEntity<int>)
        // Created, CreatedBy, LastModified, LastModifiedBy, IsDeleted, DeletedAt, DeletedBy configured automatically

        builder.HasQueryFilter(pi => !pi.Product.IsDeleted);
    }
}
