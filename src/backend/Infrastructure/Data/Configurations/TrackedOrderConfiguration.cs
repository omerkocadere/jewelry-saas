using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TrackedOrderConfiguration : IEntityTypeConfiguration<TrackedOrder>
{
    public void Configure(EntityTypeBuilder<TrackedOrder> builder)
    {
        builder.Property(o => o.ExternalOrderId).HasMaxLength(TrackedOrder.ExternalIdMaxLength);
        builder.Property(o => o.ExternalOrderNumber).HasMaxLength(TrackedOrder.ExternalIdMaxLength);
        builder.Property(o => o.CustomerName).HasMaxLength(TrackedOrder.NameMaxLength);
        builder.Property(o => o.Phone).HasMaxLength(TrackedOrder.PhoneMaxLength);
        builder.Property(o => o.City).HasMaxLength(TrackedOrder.PlaceMaxLength);
        builder.Property(o => o.District).HasMaxLength(TrackedOrder.PlaceMaxLength);
        builder.Property(o => o.AddressLine).HasMaxLength(TrackedOrder.AddressMaxLength);
        builder.Property(o => o.PaymentNote).HasMaxLength(TrackedOrder.NoteMaxLength);
        builder.Property(o => o.GiftNote).HasMaxLength(TrackedOrder.NoteMaxLength);
        builder.Property(o => o.CustomerNote).HasMaxLength(TrackedOrder.NoteMaxLength);
        builder.Property(o => o.Note).HasMaxLength(TrackedOrder.NoteMaxLength);
        builder.Property(o => o.Carrier).HasMaxLength(TrackedOrder.CarrierMaxLength);
        builder.Property(o => o.TrackingNumber).HasMaxLength(TrackedOrder.TrackingNumberMaxLength);
        builder.Property(o => o.TrackingLink).HasMaxLength(TrackedOrder.TrackingLinkMaxLength);
        builder.Property(o => o.SearchKey).HasMaxLength(TrackedOrder.SearchKeyMaxLength);
        builder.Property(o => o.ShippingFee).HasPrecision(18, 2);
        builder.Property(o => o.Total).HasPrecision(18, 2);
        builder.Ignore(o => o.IsManual);

        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.TrackedOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Calls).WithOne().HasForeignKey(c => c.TrackedOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Events).WithOne().HasForeignKey(e => e.TrackedOrderId).OnDelete(DeleteBehavior.Cascade);

        // The shop's own number, once.
        builder.HasIndex(o => new { o.TenantId, o.Number }).IsUnique();

        // A web order is brought in once: the sync of two servers, or a turn overlapping the last, cannot add it twice.
        builder
            .HasIndex(o => new { o.TenantId, o.ExternalOrderId })
            .IsUnique()
            .HasFilter("[ExternalOrderId] IS NOT NULL");

        // The list: a shop's orders by status, newest first — the default view is the open ones.
        builder.HasIndex(o => new
        {
            o.TenantId,
            o.Status,
            o.OrderedAt,
        });
    }
}
