using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.TenantCategorySettings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantCategorySettingsConfiguration : IEntityTypeConfiguration<TenantCategorySetting>
{
    public void Configure(EntityTypeBuilder<TenantCategorySetting> builder)
    {
        builder.Property(tcs => tcs.ProfitMargin).HasPrecision(5, 2);

        builder.Property(tcs => tcs.DefaultPricingMode).HasDefaultValue(PricingMode.GramBased);

        // Prevents duplicate tenant-category combinations
        builder.HasIndex(tcs => new { tcs.TenantId, tcs.CategoryId }).IsUnique();

        // Category relationship is configured from CategoryConfiguration
    }
}
