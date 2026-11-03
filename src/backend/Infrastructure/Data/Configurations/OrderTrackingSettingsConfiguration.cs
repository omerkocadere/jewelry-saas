using System.Text.Encodings.Web;
using System.Text.Json;
using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderTrackingSettingsConfiguration : IEntityTypeConfiguration<OrderTrackingSettings>
{
    /// <summary>The default reasons as the column holds them: readable Turkish, not <c>ü</c> escapes.</summary>
    private static readonly JsonSerializerOptions DefaultReasonsJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public void Configure(EntityTypeBuilder<OrderTrackingSettings> builder)
    {
        builder.Property(s => s.MerchantId).HasMaxLength(OrderTrackingSettings.MerchantIdMaxLength);

        // Each a JSON array, read and written whole with the row: a few dozen short strings never queried by.
        builder.PrimitiveCollection(s => s.PlatingChoices).HasDefaultValueSql("N'[]'");
        builder.PrimitiveCollection(s => s.PaymentNoteChoices).HasDefaultValueSql("N'[]'");
        builder.PrimitiveCollection(s => s.OrderNoteChoices).HasDefaultValueSql("N'[]'");
        // The cancel reasons are the one list that is never empty — a cancel is picked from it — so a row older than the
        // column starts with the defaults, the migration adding the column with the same value.
        builder
            .PrimitiveCollection(s => s.CancelReasonChoices)
            .HasDefaultValueSql(
                $"N'{JsonSerializer.Serialize(OrderTrackingSettings.DefaultCancelReasons, DefaultReasonsJson)}'"
            );

        // A tenant whose row is older than the column reads the default — the migration adds it with the same value.
        builder.Property(s => s.DuplicateWindowDays).HasDefaultValue(OrderTrackingSettings.DefaultDuplicateWindowDays);

        // Off until the owner turns it on; a row older than the column reads off — the migration adds it with the same value.
        builder.Property(s => s.DhlExportOn).HasDefaultValue(false);

        // One row per tenant. Leading with TenantId, it also serves the tenant filter.
        builder.HasIndex(s => s.TenantId).IsUnique();

        // The domain keeps the list it has when handed none and the validator refuses an empty one; the table holds the
        // line for anything that skips both.
        builder.ToTable(table =>
            table.HasCheckConstraint("CK_OrderTrackingSettings_CancelReasons", "[CancelReasonChoices] <> N'[]'")
        );
    }
}
