using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockProductSnapshotConfiguration : IEntityTypeConfiguration<InventoryStockProductSnapshot>
{
    public void Configure(EntityTypeBuilder<InventoryStockProductSnapshot> builder)
    {
        builder.HasKey(x => new { x.InventoryStockId, x.ProductId });

        builder.Property(x => x.StoreName).HasMaxLength(200).IsRequired();

        builder.Property(x => x.Code).HasMaxLength(50);
        builder.Property(x => x.CustomBarcode).HasMaxLength(100);
        builder.Property(x => x.ShortCode).HasMaxLength(50);
        builder.Property(x => x.CategoryName).HasMaxLength(200);
        // CategoryId / StoreId / ProductId are stored as historical references — no FK
        // constraints so deleted entities do not block record creation or report queries.
        builder.Property(x => x.GrossWeight).HasPrecision(9, 2);
        builder.Property(x => x.NetWeight).HasPrecision(9, 2);
        builder.Property(x => x.ImageKey).HasMaxLength(500).IsUnicode(false).IsRequired(false);

        // Drives the GetInventoryScanProducts query: filter by session + Kind, then
        // apply optional StoreId / State / category filters.
        builder.HasIndex(x => new { x.InventoryStockId, x.Kind });

        // A frozen row carries its count's tenant and is held to it by the pair, as a read is.
        builder
            .HasOne(x => x.InventoryStock)
            .WithMany(s => s.ProductSnapshots)
            .HasForeignKey(x => new { x.TenantId, x.InventoryStockId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.ClientSetNull);
    }
}
