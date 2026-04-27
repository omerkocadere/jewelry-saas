using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockProductSnapshotConfiguration : IEntityTypeConfiguration<InventoryStockProductSnapshot>
{
    public void Configure(EntityTypeBuilder<InventoryStockProductSnapshot> builder)
    {
        builder.HasKey(x => new { x.InventoryStockId, x.ProductId });

        builder.Property(x => x.StoreName).HasMaxLength(200).IsRequired();

        // Persist Kind as a small int — readable in the DB, cheap to filter on.
        builder.Property(x => x.Kind).HasConversion<int>();

        builder.Property(x => x.Code).HasMaxLength(50);
        builder.Property(x => x.CustomBarcode).HasMaxLength(100);
        builder.Property(x => x.ShortCode).HasMaxLength(50);
        builder.Property(x => x.CategoryName).HasMaxLength(200);
        // CategoryId / StoreId / ProductId are stored as historical references — no FK
        // constraints so deleted entities do not block record creation or report queries.
        builder.Property(x => x.GrossWeight).HasPrecision(9, 3);
        builder.Property(x => x.NetWeight).HasPrecision(9, 3);

        // Drives the GetInventoryScanProducts query: filter by session + Kind, then
        // apply optional StoreId / State / category filters.
        builder.HasIndex(x => new { x.InventoryStockId, x.Kind });

        // See ProductImageConfiguration for the rationale behind IsRequired(false).
        builder.HasOne(x => x.InventoryStock).WithMany(s => s.ProductSnapshots).IsRequired(false);
    }
}
