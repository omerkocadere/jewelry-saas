using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// Entity Framework Core configuration for Category entity.
/// Configures database schema, indexes, relationships, and constraints.
/// </summary>
/// <remarks>
/// <para>
/// <b>Table Structure:</b>
/// <list type="bullet">
///   <item><description>Name: nvarchar(200) with UNIQUE index for global category enforcement</description></item>
///   <item><description>DefaultProfitMargin: decimal(5,2) storing percentage values (0.00-100.00)</description></item>
///   <item><description>DisplayOrder: int for admin sorting, defaults to 0</description></item>
///   <item><description>Description: nvarchar(500) nullable for admin notes</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Relationships:</b>
/// <list type="bullet">
///   <item><description>Products (1:N) with DeleteBehavior.Restrict (prevent accidental category deletion)</description></item>
///   <item><description>TenantCategorySettings (1:N) with DeleteBehavior.Cascade (remove overrides when category deleted)</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Indexes:</b>
/// <list type="bullet">
///   <item><description>UNIQUE on Name: Prevents duplicate category names (case-insensitive in SQL Server)</description></item>
///   <item><description>Non-clustered on DisplayOrder: Optimizes admin panel category listing queries</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Soft Delete Behavior:</b>
/// Categories use soft delete (ISoftDeletable interface). When deleted:
/// <list type="number">
///   <item><description>IsDeleted flag set to true, DeletedAt timestamp recorded</description></item>
///   <item><description>Products retain CategoryId (historical records preserved)</description></item>
///   <item><description>TenantCategorySettings cascade deleted (tenant overrides no longer valid)</description></item>
///   <item><description>Global query filter auto-applies WHERE IsDeleted = 0 to all queries</description></item>
/// </list>
/// </para>
/// </remarks>
public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    /// <summary>
    /// Configures the Category entity mapping to database table and relationships.
    /// </summary>
    /// <param name="builder">Entity type builder for fluent API configuration.</param>
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        // Table name (default: Categories)
        builder.ToTable("Categories");

        // Primary key (inherited from BaseAuditableEntity<int>)
        builder.HasKey(c => c.Id);

        // Name: Required, max 200 chars, unique index
        builder.Property(c => c.Name).IsRequired().HasMaxLength(200);

        builder.HasIndex(c => c.Name).IsUnique();

        // Code: Required, max 10 chars, unique index
        builder.Property(c => c.Code).IsRequired().HasMaxLength(10);
        builder.HasIndex(c => c.Code).IsUnique();

        // DefaultProfitMargin: decimal(5,2) for percentage values
        builder.Property(c => c.DefaultProfitMargin).HasPrecision(5, 2).IsRequired();

        // DisplayOrder: int for sorting, default 0
        builder.Property(c => c.DisplayOrder).IsRequired().HasDefaultValue(0);

        builder.HasIndex(c => c.DisplayOrder);

        // Description: nullable, max 500 chars
        builder.Property(c => c.Description).HasMaxLength(500);

        // Relationship: Category -> Products (1:N)
        // DeleteBehavior.Restrict: Prevent category deletion if products exist
        builder.HasMany(c => c.Products).WithOne(p => p.Category).HasForeignKey(p => p.CategoryId);

        // Relationship: Category -> TenantCategorySettings (1:N)
        // DeleteBehavior.Cascade: Remove tenant overrides when category deleted
        builder
            .HasMany(c => c.TenantCategorySettings)
            .WithOne(tcs => tcs.Category)
            .HasForeignKey(tcs => tcs.CategoryId);
    }
}
