using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    /// <summary>
    /// Configures the Category entity mapping to database table and relationships.
    /// </summary>
    /// <param name="builder">Entity type builder for fluent API configuration.</param>
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        // Name: Required, max 200 chars, unique index
        builder.Property(c => c.Name).IsRequired().HasMaxLength(200);

        builder.HasIndex(c => c.Name).IsUnique();

        // Code: Required, max 10 chars, unique index
        builder.Property(c => c.Code).IsRequired().HasMaxLength(10);
        builder.HasIndex(c => c.Code).IsUnique();

        // DisplayOrder: int for sorting, default 0
        // NOTE: DisplayOrder index removed - categories are few, table scan is efficient for sorting
        builder.Property(c => c.DisplayOrder).IsRequired().HasDefaultValue(0);

        // Description: nullable, max 500 chars
        builder.Property(c => c.Description).HasMaxLength(500);

        // Relationship: Category -> Products (1:N)
        // DeleteBehavior.Restrict: Prevent category deletion if products exist
        builder
            .HasMany(c => c.Products)
            .WithOne(p => p.Category)
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        // Relationship: Category -> TenantCategorySettings (1:N)
        // DeleteBehavior.Cascade: Remove tenant overrides when category deleted
        builder
            .HasMany(c => c.TenantCategorySettings)
            .WithOne(tcs => tcs.Category)
            .HasForeignKey(tcs => tcs.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
