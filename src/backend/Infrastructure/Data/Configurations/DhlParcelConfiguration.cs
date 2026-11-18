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
        // Folded before it is stored, and the term the same way before it is sent (DhlParcel.SearchKeyOf), so the
        // database compares them exactly, as the order list's keys.
        builder
            .Property(p => p.SearchKey)
            .HasMaxLength(DhlParcel.SearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");

        // A parcel per tracking number in a tenant: two uploads of overlapping exports at once, the second row is
        // refused here and its upload reads the parcel again.
        builder.HasIndex(p => new { p.TenantId, p.TrackingNumber }).IsUnique();

        // The Kargolar list, either tab: a tenant's waiting parcels (WaitReason not null) or tied ones (null), newest ship
        // day first. It carries what the search box reads — the folded recipient and province, the tracking number's
        // end — so a search scans only this tenant's range of the tab it is on, and looks up the rows of its one page.
        builder
            .HasIndex(p => new
            {
                p.TenantId,
                p.WaitReason,
                p.ShippedOn,
            })
            .IncludeProperties(p => new { p.SearchKey, p.TrackingNumber });

        // The orders holding a parcel carry its tenant and are held to it by the pair.
        builder.HasAlternateKey(p => new { p.TenantId, p.Id });

        builder.ToTable(table =>
        {
            // The tracking number is the parcel: a row without one is refused by the domain, and here.
            table.HasCheckConstraint("CK_DhlParcels_TrackingNumber", $"[{nameof(DhlParcel.TrackingNumber)}] <> N''");
            // A parcel waits beside the order it would have tied to exactly when its reason names one (DhlParcel.Wait);
            // one untied by hand (DhlParcel.Untied) or set aside by one (DhlParcel.Dismiss) names none.
            // IS NOT NULL is spelled out and ISNULL guards the reason: a CHECK passes on UNKNOWN, and NULL IN (2, 3) is
            // UNKNOWN — an order with no reason would pass.
            table.HasCheckConstraint(
                "CK_DhlParcels_Wait",
                $"([{nameof(DhlParcel.WaitReason)}] IS NULL AND [{nameof(DhlParcel.WaitOrderId)}] IS NULL) "
                    + $"OR (ISNULL([{nameof(DhlParcel.WaitReason)}], 0) IN ({(int)DhlWaitReason.NoOrder}, {(int)DhlWaitReason.UntiedByHand}, {(int)DhlWaitReason.Dismissed}) AND [{nameof(DhlParcel.WaitOrderId)}] IS NULL) "
                    + $"OR (ISNULL([{nameof(DhlParcel.WaitReason)}], 0) IN ({(int)DhlWaitReason.OrderHasOtherNumber}, {(int)DhlWaitReason.OrderHasParcel}) AND [{nameof(DhlParcel.WaitOrderId)}] IS NOT NULL)"
            );
        });
    }
}
