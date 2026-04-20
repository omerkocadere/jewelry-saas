using KuyumSmart.Domain.InventoryStocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockConfiguration : IEntityTypeConfiguration<InventoryStock>
{
    public void Configure(EntityTypeBuilder<InventoryStock> builder)
    {
        builder.Property(s => s.Notes).HasMaxLength(2000);

        builder.HasOne(s => s.Tenant).WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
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
