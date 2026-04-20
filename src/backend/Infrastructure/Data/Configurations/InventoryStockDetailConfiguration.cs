using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockDetailConfiguration : IEntityTypeConfiguration<InventoryStockDetail>
{
    public void Configure(EntityTypeBuilder<InventoryStockDetail> builder)
    {
        builder.HasOne(d => d.Product).WithMany().HasForeignKey(d => d.ProductId).OnDelete(DeleteBehavior.Restrict);

        // Unique: same product cannot appear twice in same scan session
        builder.HasIndex(d => new { d.InventoryStockId, d.ProductId }).IsUnique();
    }
}
