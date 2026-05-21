using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(200);
        builder.HasIndex(c => c.Name).IsUnique();

        builder.Property(c => c.Code).HasMaxLength(10);
        builder.HasIndex(c => c.Code).IsUnique();

        // DisplayOrder index removed — categories are few, table scan is efficient for sorting
        builder.Property(c => c.DisplayOrder).HasDefaultValue(0);

        builder.Property(c => c.Description).HasMaxLength(500);

        // MeasurementType: defaults to None (0) — no measurement
        builder.Property(c => c.MeasurementType).HasDefaultValue(CategoryMeasurementType.None);

        // MeasurementMin / MeasurementMax: optional range bounds, precision(5,2): 0.00 – 999.99
        builder.Property(c => c.MeasurementMin).HasPrecision(5, 2);
        builder.Property(c => c.MeasurementMax).HasPrecision(5, 2);

        // Prevent category deletion if products exist
        builder
            .HasMany(c => c.Products)
            .WithOne(p => p.Category)
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
