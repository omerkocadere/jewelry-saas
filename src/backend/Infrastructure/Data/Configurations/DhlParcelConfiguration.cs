using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class DhlParcelConfiguration : IEntityTypeConfiguration<DhlParcel>
{
    public void Configure(EntityTypeBuilder<DhlParcel> builder)
    {
        builder.Property(p => p.TrackingNumber).HasMaxLength(DhlParcel.TrackingNumberMaxLength);
        builder.Property(p => p.Reference).HasMaxLength(DhlParcel.ReferenceMaxLength);
        builder.Property(p => p.RecipientName).HasMaxLength(DhlParcel.RecipientNameMaxLength);
        builder.Property(p => p.City).HasMaxLength(DhlParcel.CityMaxLength);
        builder.Property(p => p.StatusText).HasMaxLength(DhlParcel.StatusTextMaxLength);
        builder.Property(p => p.ShortStatus).HasMaxLength(DhlParcel.ShortStatusMaxLength);
        builder.Property(p => p.Source).HasMaxLength(DhlParcel.SourceMaxLength);
        builder.Property(p => p.DoorAmount).HasPrecision(18, 2);

        // A parcel per tracking number in a tenant: two uploads of overlapping exports at once, the second row is
        // refused here and its upload reads the parcel again.
        builder.HasIndex(p => new { p.TenantId, p.TrackingNumber }).IsUnique();

        // The waiting list: a tenant's waiting parcels, newest ship day first.
        builder.HasIndex(p => new
        {
            p.TenantId,
            p.WaitReason,
            p.ShippedOn,
        });

        // The orders holding a parcel carry its tenant and are held to it by the pair.
        builder.HasAlternateKey(p => new { p.TenantId, p.Id });
    }
}
