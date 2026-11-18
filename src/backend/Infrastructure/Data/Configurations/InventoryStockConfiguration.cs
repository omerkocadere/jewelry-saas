using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockConfiguration : IEntityTypeConfiguration<InventoryStock>
{
    public void Configure(EntityTypeBuilder<InventoryStock> builder)
    {
        builder.Property(s => s.Notes).HasMaxLength(2000);

        // StoreName is denormalized at scan time so reports survive store rename/delete.
        builder.Property(s => s.StoreName).HasMaxLength(200).IsRequired();

        // CategoryName is frozen at scan-open (display/audit), same rationale as StoreName.
        // CategoryId stays a plain nullable int — no FK/navigation by design: the scope is a
        // historical snapshot, and Category is global (no tenant filter) so no join is needed.
        builder.Property(s => s.CategoryName).HasMaxLength(200);

        builder.Property(s => s.ScanType).IsRequired();

        builder.Property(s => s.AutoCanceled).HasDefaultValue(false);

        // Count columns default to 0 at the DB level so the RFID SP can omit them from INSERTs.
        builder.Property(s => s.StockAtCount).HasDefaultValue(0);
        builder.Property(s => s.TagsScanned).HasDefaultValue(0);
        builder.Property(s => s.FoundCount).HasDefaultValue(0);
        builder.Property(s => s.MissingCount).HasDefaultValue(0);
        builder.Property(s => s.SurplusCount).HasDefaultValue(0);
        builder.Property(s => s.StateChangedCount).HasDefaultValue(0);
        builder.Property(s => s.StateChangedGrossWeightTotal).HasPrecision(9, 2).HasDefaultValue(0m).HasSentinel(0m);
        builder.Property(s => s.StockGrossWeightTotal).HasPrecision(9, 2).HasDefaultValue(0m).HasSentinel(0m);
        builder.Property(s => s.FoundGrossWeightTotal).HasPrecision(9, 2).HasDefaultValue(0m).HasSentinel(0m);
        builder.Property(s => s.MissingGrossWeightTotal).HasPrecision(9, 2).HasDefaultValue(0m).HasSentinel(0m);
        builder.Property(s => s.SurplusGrossWeightTotal).HasPrecision(9, 2).HasDefaultValue(0m).HasSentinel(0m);

        builder
            .HasOne(s => s.Store)
            .WithMany()
            .HasForeignKey(s => new { s.TenantId, s.StoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // A count's reads, frozen rows and counters carry its tenant and are held to it by this pair. The device's
        // procedures write them by hand (Scripts/RFID_SPs.sql, QR_SPs.sql), so they name the tenant too.
        builder.HasAlternateKey(s => new { s.TenantId, s.Id });

        // covers StoreId-only, date-range, and combined queries
        builder.HasIndex(s => new
        {
            s.TenantId,
            s.StoreId,
            s.Created,
        });
        // covers date-only queries without StoreId filter
        builder.HasIndex(s => new { s.TenantId, s.Created });

        // Enforces a single open QR scan per (Tenant, Store). RFID rows and non-open QR rows are
        // excluded via the filtered index condition so they do not consume uniqueness slots.
        builder.HasIndex(s => new { s.TenantId, s.StoreId }).HasFilter("[Status] = 1 AND [ScanType] = 2").IsUnique();
    }
}
