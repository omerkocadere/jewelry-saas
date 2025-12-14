using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// Entity Framework Core configuration for TenantCategorySettings entity.
/// Configures database schema, composite unique constraint, and relationships.
/// </summary>
/// <remarks>
/// <para>
/// <b>Table Structure:</b>
/// <list type="bullet">
///   <item><description>TenantId: FK to Tenants table (int, required)</description></item>
///   <item><description>CategoryId: FK to Categories table (int, required)</description></item>
///   <item><description>ProfitMargin: decimal(5,2) storing percentage override (0.00-100.00)</description></item>
///   <item><description>Composite UNIQUE constraint on (TenantId, CategoryId): One override per tenant per category</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Relationships:</b>
/// <list type="bullet">
///   <item><description>Tenant (N:1) with DeleteBehavior.Cascade: Remove overrides when tenant deleted</description></item>
///   <item><description>Category (N:1) with DeleteBehavior.Cascade: Remove overrides when category deleted</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Unique Constraint Logic:</b>
/// Composite unique index on (TenantId, CategoryId) ensures:
/// <list type="bullet">
///   <item><description>Each tenant can have maximum ONE profit margin override per category</description></item>
///   <item><description>Attempting duplicate INSERT will throw SQL constraint violation</description></item>
///   <item><description>Application layer should check existence before creating new settings</description></item>
/// </list>
///
/// <code>
/// // Query example (returns null or existing setting):
/// var existing = await context.TenantCategorySettings
///     .FirstOrDefaultAsync(tcs => tcs.TenantId == tenantId &amp;&amp; tcs.CategoryId == categoryId);
/// </code>
/// </para>
///
/// <para>
/// <b>Cascade Delete Scenarios:</b>
/// <list type="number">
///   <item><description><b>Tenant Deleted:</b> All TenantCategorySettings for that tenant CASCADE deleted (expected behavior - tenant gone)</description></item>
///   <item><description><b>Category Deleted:</b> All TenantCategorySettings for that category CASCADE deleted (expected - category no longer exists)</description></item>
///   <item><description><b>Products Unaffected:</b> Product.CategoryId retains reference even if TenantCategorySettings deleted (historical data preserved)</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Profit Margin Resolution with Settings:</b>
/// <code>
/// decimal GetEffectiveProfitMargin(Product product, int tenantId)
/// {
///     // Step 1: Check product-level override
///     if (product.ProfitMargin.HasValue)
///         return product.ProfitMargin.Value;
///
///     // Step 2: Check tenant-category override (THIS TABLE)
///     var tenantSetting = context.TenantCategorySettings
///         .FirstOrDefault(tcs => tcs.TenantId == tenantId &amp;&amp; tcs.CategoryId == product.CategoryId);
///     if (tenantSetting != null)
///         return tenantSetting.ProfitMargin;
///
///     // Step 3: Fallback to category default
///     return product.Category.DefaultProfitMargin;
/// }
/// </code>
/// </para>
/// </remarks>
public class TenantCategorySettingsConfiguration : IEntityTypeConfiguration<TenantCategorySettings>
{
    /// <summary>
    /// Configures the TenantCategorySettings entity mapping to database table and relationships.
    /// </summary>
    /// <param name="builder">Entity type builder for fluent API configuration.</param>
    public void Configure(EntityTypeBuilder<TenantCategorySettings> builder)
    {
        // Table name (default: TenantCategorySettings)
        builder.ToTable("TenantCategorySettings");

        // Primary key (inherited from BaseAuditableEntity<int>)
        builder.HasKey(tcs => tcs.Id);

        // ProfitMargin: decimal(5,2) for percentage values
        builder.Property(tcs => tcs.ProfitMargin).HasPrecision(5, 2).IsRequired();

        // Composite unique index on (TenantId, CategoryId)
        // Prevents duplicate tenant-category combinations
        builder.HasIndex(tcs => new { tcs.TenantId, tcs.CategoryId }).IsUnique();

        // Relationship: TenantCategorySettings -> Tenant (N:1)
        // DeleteBehavior.Cascade: Remove settings when tenant deleted
        builder
            .HasOne(tcs => tcs.Tenant)
            .WithMany() // Tenant doesn't have inverse navigation
            .HasForeignKey(tcs => tcs.TenantId);

        // Relationship: TenantCategorySettings -> Category (N:1)
        // DeleteBehavior.Cascade: Remove settings when category deleted
        builder
            .HasOne(tcs => tcs.Category)
            .WithMany(c => c.TenantCategorySettings)
            .HasForeignKey(tcs => tcs.CategoryId);

        // Audit fields (inherited from BaseAuditableEntity<int>)
        // Created, CreatedBy, LastModified, LastModifiedBy configured automatically
    }
}
