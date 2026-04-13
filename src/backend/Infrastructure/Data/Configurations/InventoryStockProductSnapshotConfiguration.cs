using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class InventoryStockProductSnapshotConfiguration : IEntityTypeConfiguration<InventoryStockProductSnapshot>
{
    public void Configure(EntityTypeBuilder<InventoryStockProductSnapshot> builder)
    {
        builder.HasKey(x => new { x.InventoryStockId, x.ProductId });

        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CustomBarcode).HasMaxLength(100);
        builder.Property(x => x.ShortCode).HasMaxLength(50);
        builder.Property(x => x.CategoryName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.GrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.NetWeight).HasPrecision(9, 3);

        // ProductId is stored as a historical reference — no FK constraint so
        // sold/deleted products can be removed from Products without blocking.
        builder.Property(x => x.ProductId).IsRequired();

        builder
            .HasOne(x => x.InventoryStock)
            .WithMany(s => s.ProductSnapshots)
            .HasForeignKey(x => x.InventoryStockId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
