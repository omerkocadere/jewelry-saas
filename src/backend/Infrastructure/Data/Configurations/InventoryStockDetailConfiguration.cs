using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockDetailConfiguration : IEntityTypeConfiguration<InventoryStockDetail>
{
    public void Configure(EntityTypeBuilder<InventoryStockDetail> builder)
    {
        // EPC: raw tag value from the RFID device. varchar(200) matches the device protocol.
        builder.Property(d => d.Epc).HasColumnName("EPC").HasColumnType("varchar(200)");

        // Override the default cascade — sold/deleted products must not cascade-delete scan history.
        // IsRequired(false) suppresses the EF query-filter warning for Product (which carries
        // SoftDelete + TenantFilter); see ProductImageConfiguration for the rationale.
        builder
            .HasOne(d => d.Product)
            .WithMany()
            .HasForeignKey(d => d.ProductId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Unique: same EPC cannot appear twice in the same scan session.
        builder.HasIndex(d => new { d.InventoryStockId, d.Epc }).IsUnique();

        // Non-unique: supports the statistics join on ProductId.
        builder.HasIndex(d => new { d.InventoryStockId, d.ProductId });

        // Same rationale as the Product relationship above.
        builder.HasOne(d => d.InventoryStock).WithMany(s => s.Details).IsRequired(false);
    }
}
