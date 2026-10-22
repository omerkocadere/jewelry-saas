using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderTrackingSettingsConfiguration : IEntityTypeConfiguration<OrderTrackingSettings>
{
    public void Configure(EntityTypeBuilder<OrderTrackingSettings> builder)
    {
        builder.Property(s => s.MerchantId).HasMaxLength(OrderTrackingSettings.MerchantIdMaxLength);

        // One row per shop. Leading with TenantId, it also serves the tenant filter.
        builder.HasIndex(s => s.TenantId).IsUnique();
    }
}
