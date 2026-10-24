using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderTrackingSettingsConfiguration : IEntityTypeConfiguration<OrderTrackingSettings>
{
    public void Configure(EntityTypeBuilder<OrderTrackingSettings> builder)
    {
        builder.Property(s => s.MerchantId).HasMaxLength(OrderTrackingSettings.MerchantIdMaxLength);

        // Each a JSON array, read and written whole with the row: a few dozen short strings never queried by.
        builder.PrimitiveCollection(s => s.PlatingChoices).HasDefaultValueSql("N'[]'");
        builder.PrimitiveCollection(s => s.PaymentNoteChoices).HasDefaultValueSql("N'[]'");
        builder.PrimitiveCollection(s => s.OrderNoteChoices).HasDefaultValueSql("N'[]'");

        // One row per shop. Leading with TenantId, it also serves the tenant filter.
        builder.HasIndex(s => s.TenantId).IsUnique();
    }
}
