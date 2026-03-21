using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.TenantCategorySettings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class TenantCategorySettingsConfiguration : IEntityTypeConfiguration<TenantCategorySetting>
{
    /// <summary>
    /// Configures the TenantCategorySettings entity mapping to database table and relationships.
    /// </summary>
    /// <param name="builder">Entity type builder for fluent API configuration.</param>
    public void Configure(EntityTypeBuilder<TenantCategorySetting> builder)
    {
        // ProfitMargin: decimal(5,2) for percentage values
        builder.Property(tcs => tcs.ProfitMargin).HasPrecision(5, 2).IsRequired();

        // DefaultPricingMode: stored as int (0=WeightBased, 1=FixedPrice); hint for new products in this category
        builder
            .Property(tcs => tcs.DefaultPricingMode)
            .HasConversion<int>()
            .HasDefaultValue(PricingMode.MetalRate)
            .IsRequired();

        // Composite unique index on (TenantId, CategoryId)
        // Prevents duplicate tenant-category combinations
        builder.HasIndex(tcs => new { tcs.TenantId, tcs.CategoryId }).IsUnique();

        // Relationship: TenantCategorySettings -> Tenant (N:1)
        builder
            .HasOne(tcs => tcs.Tenant)
            .WithMany() // Tenant doesn't have inverse navigation
            .HasForeignKey(tcs => tcs.TenantId);

        // Relationship: TenantCategorySettings -> Category (N:1)
        builder
            .HasOne(tcs => tcs.Category)
            .WithMany(c => c.TenantCategorySettings)
            .HasForeignKey(tcs => tcs.CategoryId);
    }
}
