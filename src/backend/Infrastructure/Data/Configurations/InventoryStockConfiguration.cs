using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class InventoryStockConfiguration : IEntityTypeConfiguration<InventoryStock>
{
    public void Configure(EntityTypeBuilder<InventoryStock> builder)
    {
        builder.Property(s => s.Notes).HasMaxLength(2000);
        builder.Property(s => s.Created).IsRequired();

        // Foreign keys
        builder.HasOne(s => s.Tenant).WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(s => s.Store).WithMany().HasForeignKey(s => s.StoreId).OnDelete(DeleteBehavior.Restrict);

        // Indexes
        builder.HasIndex(s => new { s.TenantId, s.StoreId });
        builder.HasIndex(s => new { s.TenantId, s.Created });

        // Relationship: cascade delete details when stock is deleted
        builder
            .HasMany(s => s.Details)
            .WithOne(d => d.InventoryStock)
            .HasForeignKey(d => d.InventoryStockId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
