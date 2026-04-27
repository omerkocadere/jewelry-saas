using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockDetailConfiguration : IEntityTypeConfiguration<InventoryStockDetail>
{
    public void Configure(EntityTypeBuilder<InventoryStockDetail> builder)
    {
        // Override the default cascade — sold/deleted products must not cascade-delete scan history.
        builder.HasOne(d => d.Product).WithMany().HasForeignKey(d => d.ProductId).OnDelete(DeleteBehavior.Restrict);

        // Unique: same product cannot appear twice in same scan session
        builder.HasIndex(d => new { d.InventoryStockId, d.ProductId }).IsUnique();

        // See ProductImageConfiguration for the rationale behind IsRequired(false).
        builder.HasOne(d => d.InventoryStock).WithMany(s => s.Details).IsRequired(false);
    }
}
