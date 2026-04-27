using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockConfiguration : IEntityTypeConfiguration<InventoryStock>
{
    public void Configure(EntityTypeBuilder<InventoryStock> builder)
    {
        builder.Property(s => s.Notes).HasMaxLength(2000);

        // StoreName is denormalized at scan time so reports survive store rename/delete.
        builder.Property(s => s.StoreName).HasMaxLength(200).IsRequired();

        // Count columns default to 0 at the DB level so the RFID SP can omit them from INSERTs.
        builder.Property(s => s.StockAtCount).HasDefaultValue(0);
        builder.Property(s => s.TagsScanned).HasDefaultValue(0);
        builder.Property(s => s.FoundCount).HasDefaultValue(0);
        builder.Property(s => s.MissingCount).HasDefaultValue(0);
        builder.Property(s => s.SurplusCount).HasDefaultValue(0);
        builder.Property(s => s.UnknownTags).HasDefaultValue(0);

        builder.HasOne(s => s.Store).WithMany().HasForeignKey(s => s.StoreId).OnDelete(DeleteBehavior.Restrict);

        // covers StoreId-only, date-range, and combined queries
        builder.HasIndex(s => new
        {
            s.TenantId,
            s.StoreId,
            s.Created,
        });
        // covers date-only queries without StoreId filter
        builder.HasIndex(s => new { s.TenantId, s.Created });
    }
}
