using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockDetailConfiguration : IEntityTypeConfiguration<InventoryStockDetail>
{
    public void Configure(EntityTypeBuilder<InventoryStockDetail> builder)
    {
        // EPC: raw tag value from the RFID device. varchar(200) matches the device protocol.
        // NULL for QR scan items — they have no physical RFID tag.
        builder.Property(d => d.Epc).HasColumnName("EPC").HasColumnType("varchar(200)").IsRequired(false);

        // Override the default cascade — sold/deleted products must not cascade-delete scan history.
        // IsRequired(false) is intentional even though ProductId is a NOT NULL column: Product carries the
        // soft-delete filter, and an optional relationship keeps Include() a LEFT JOIN, so the read of a
        // binned piece is not dropped from the scan. The C# property stays non-nullable; only the EF
        // relationship metadata is marked optional. See docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md.
        builder
            .HasOne(d => d.Product)
            .WithMany()
            .HasForeignKey(d => new { d.TenantId, d.ProductId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Unique: same EPC cannot appear twice in the same scan session.
        // NULL rows are excluded from the unique index by SQL Server's native NULL semantics,
        // so multiple QR scan items (no physical EPC → NULL) can coexist without violating the constraint.
        builder.HasIndex(d => new { d.InventoryStockId, d.Epc }).IsUnique().HasFilter("[EPC] IS NOT NULL");

        // Unique: same product cannot appear twice in the same scan session.
        // This makes TagsScanned = unique product count, and eliminates the need
        // for an AnyAsync round-trip in the QR command — DB enforces the constraint.
        builder.HasIndex(d => new { d.InventoryStockId, d.ProductId }).IsUnique();

        // A read carries its count's tenant and is held to it by the pair. No cascade: a count's reads are its
        // history, taken away with it only on purpose.
        builder
            .HasOne(d => d.InventoryStock)
            .WithMany(s => s.Details)
            .HasForeignKey(d => new { d.TenantId, d.InventoryStockId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.ClientSetNull);
    }
}
