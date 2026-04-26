using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockDetailConfiguration : IEntityTypeConfiguration<InventoryStockDetail>
{
    public void Configure(EntityTypeBuilder<InventoryStockDetail> builder)
    {
        builder.HasOne(d => d.Product).WithMany().HasForeignKey(d => d.ProductId).OnDelete(DeleteBehavior.Restrict);

        // IsRequired(false): InventoryStock has a global TenantFilter query filter.
        // When InventoryStock is filtered out (e.g., different tenant in SuperAdmin context),
        // the optional relationship allows InventoryStockDetail.InventoryStock to be null
        // instead of triggering an EF Core "required end filtered out" model warning.
        // NRT (Nullable=enable) keeps the FK column NOT NULL in the schema — only the
        // EF Core model "required" flag changes, suppressing the startup warning.
        builder
            .HasOne(d => d.InventoryStock)
            .WithMany(s => s.Details)
            .HasForeignKey(d => d.InventoryStockId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);

        // Unique: same product cannot appear twice in same scan session
        builder.HasIndex(d => new { d.InventoryStockId, d.ProductId }).IsUnique();
    }
}
