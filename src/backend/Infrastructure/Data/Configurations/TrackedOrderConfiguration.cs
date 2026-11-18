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
        builder.Property(o => o.CustomerKey).HasMaxLength(TrackedOrder.CustomerKeyMaxLength);
        builder.Property(o => o.City).HasMaxLength(TrackedOrder.PlaceMaxLength);
        builder.Property(o => o.District).HasMaxLength(TrackedOrder.PlaceMaxLength);
        builder.Property(o => o.AddressLine).HasMaxLength(TrackedOrder.AddressMaxLength);
        builder.Property(o => o.GiftNote).HasMaxLength(TrackedOrder.NoteMaxLength);
        builder.Property(o => o.CustomerNote).HasMaxLength(TrackedOrder.NoteMaxLength);
        builder.Property(o => o.Note).HasMaxLength(TrackedOrder.NoteMaxLength);
        builder.Property(o => o.CancelNote).HasMaxLength(TrackedOrder.CancelNoteMaxLength);
        builder.Property(o => o.CallBackNote).HasMaxLength(TrackedOrder.CallBackNoteMaxLength);
        builder.Property(o => o.Carrier).HasMaxLength(TrackedOrder.CarrierMaxLength);
        builder.Property(o => o.TrackingNumber).HasMaxLength(TrackedOrder.TrackingNumberMaxLength);
        builder.Property(o => o.TrackingLink).HasMaxLength(TrackedOrder.TrackingLinkMaxLength);
        builder.Property(o => o.CarrierStatusText).HasMaxLength(TrackedOrder.CarrierStatusTextMaxLength);
        // The keys are folded before they are stored, and the term the same way before it is sent (OrderSearchText),
        // so the database compares them exactly: the Turkish collation's case-and-accent rules have nothing left to
        // match and only slow every substring scan.
        builder
            .Property(o => o.CustomerSearchKey)
            .HasMaxLength(TrackedOrder.CustomerSearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder
            .Property(o => o.PhoneSearchKey)
            .HasMaxLength(TrackedOrder.PhoneSearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder
            .Property(o => o.NumberSearchKey)
            .HasMaxLength(TrackedOrder.NumberSearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder.Property(o => o.ShippingFee).HasPrecision(18, 2);
        builder.Property(o => o.Total).HasPrecision(18, 2);
        builder.Property(o => o.RemainingCollection).HasPrecision(18, 2);
        builder.Ignore(o => o.IsManual);

        // A WhatsApp order's customer: a record with orders is never deleted from under them.
        builder
            .HasOne(o => o.Customer)
            .WithMany()
            .HasForeignKey(o => new { o.TenantId, o.CustomerId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // The parcel of DHL's export the order holds, of its own tenant: a parcel held by an order is never deleted from
        // under it ("Eşleşmeyi kaldır" lets it go first).
        builder
            .HasOne<DhlParcel>()
            .WithMany()
            .HasForeignKey(o => new { o.TenantId, o.DhlParcelId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // The list's status filter splits Kargoda into DHL's steps: "who do I call today" reads a step's orders.
        builder.HasIndex(o => new { o.TenantId, o.CarrierStep });

        // A piece carries its order's tenant, and the key to the order is the pair: the database refuses a piece under
        // another tenant's number, or under none — the sync saves with no tenant session, so nothing else would stop
        // it.
        builder.HasAlternateKey(o => new { o.TenantId, o.Id });
        builder
            .HasMany(o => o.Lines)
            .WithOne()
            .HasForeignKey(l => new { l.TenantId, l.TrackedOrderId })
            .HasPrincipalKey(o => new { o.TenantId, o.Id })
            .OnDelete(DeleteBehavior.Cascade);
        // Its calls and the steps of its timeline carry its tenant the same way.
        builder
            .HasMany(o => o.Calls)
            .WithOne()
            .HasForeignKey(c => new { c.TenantId, c.TrackedOrderId })
            .HasPrincipalKey(o => new { o.TenantId, o.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasMany(o => o.Events)
            .WithOne()
            .HasForeignKey(e => new { e.TenantId, e.TrackedOrderId })
            .HasPrincipalKey(o => new { o.TenantId, o.Id })
            .OnDelete(DeleteBehavior.Cascade);

        // The tenant's own number, once.
        builder.HasIndex(o => new { o.TenantId, o.Number }).IsUnique();

        // A web order is brought in once: the sync of two servers, or a turn overlapping the last, cannot add it twice.
        builder
            .HasIndex(o => new { o.TenantId, o.ExternalOrderId })
            .IsUnique()
            .HasFilter("[ExternalOrderId] IS NOT NULL");

        // The list: a tenant's orders newest first — the default view, every status — and a status's own, newest first.
        // The first carries the keys the search box reads (TrackedOrderFilterExtensions.Filter), so a search finds its
        // page's ids in this index alone (GetTrackedOrdersQueryHandler), where it looked up every order's row: on a copy
        // of KuyumSmartTest's 1,554 orders, a term that matches nothing reads 3,176 pages instead of 6,362.
        builder
            .HasIndex(o => new { o.TenantId, o.OrderedAt })
            .IncludeProperties(o => new
            {
                o.CustomerSearchKey,
                o.NumberSearchKey,
                o.PhoneSearchKey,
            });
        builder.HasIndex(o => new
        {
            o.TenantId,
            o.Status,
            o.OrderedAt,
        });

        // A customer's earlier orders and returns are read by this key, on every order opened and entered. It carries
        // what the duplicate rule filters each order by and the number it returns (OrderDuplicates.CandidatesAsync), so
        // the tenant's repeat customers and their orders are found in this index alone (with Number, the 5,000-order
        // tenant of DuplicatePlanStabilityTests reads 692 pages instead of 705, the 80,000-order one 13,520 instead of 13,839).
        builder
            .HasIndex(o => new { o.TenantId, o.CustomerKey })
            .IncludeProperties(o => new
            {
                o.Kind,
                o.Status,
                o.DuplicateDismissedAt,
                o.OrderedAt,
                o.Channel,
                o.CustomerId,
                o.Number,
            });

        // A resend or a repair points at the order it follows; that order is never deleted from under it.
        builder
            .HasOne<TrackedOrder>()
            .WithMany()
            .HasForeignKey(o => new { o.TenantId, o.SourceOrderId })
            .HasPrincipalKey(o => new { o.TenantId, o.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // The drawer's copies of an order — its resends and its repairs: the filtered index below holds only resends.
        builder.HasIndex(o => new { o.TenantId, o.SourceOrderId });

        // A returned order is sent again once — a cancelled resend aside: two tabs past the handler's check, the second
        // row is refused here.
        builder
            .HasIndex(o => o.SourceOrderId)
            .HasFilter(
                $"[{nameof(TrackedOrder.Kind)}] = {(int)OrderKind.ResendAfterReturn} AND [{nameof(TrackedOrder.SourceOrderId)}] IS NOT NULL AND [{nameof(TrackedOrder.Status)}] <> {(int)TrackedOrderStatus.Cancelled}"
            )
            .IsUnique()
            .HasDatabaseName("IX_TrackedOrders_SourceOrderId_Resend");

        // An order holds its payment note and its cancel reason by the pair (tenant, id), as a piece holds its stage: an
        // entry an order holds is retired, never deleted, and the table refuses the delete.
        builder
            .HasOne<OrderPaymentNote>()
            .WithMany()
            .HasForeignKey(o => new { o.TenantId, o.PaymentNoteId })
            .HasPrincipalKey(n => new { n.TenantId, n.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<OrderCancelReason>()
            .WithMany()
            .HasForeignKey(o => new { o.TenantId, o.CancelReasonId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // A cancelled order always says why — a reason of the tenant's list or one of the system's, never both — and no
        // other holds a reason or a note: the dialog, the domain and the validator all ask for it, and the table holds
        // the line against a script or a sync that forgets (WhatsAppCustomers' phone). IS NOT NULL is spelled out: a
        // CHECK passes on UNKNOWN.
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "CK_TrackedOrders_CancelReason",
                $"([{nameof(TrackedOrder.Status)}] = {(int)TrackedOrderStatus.Cancelled} AND (([{nameof(TrackedOrder.CancelReasonId)}] IS NOT NULL AND [{nameof(TrackedOrder.CancelSystemReason)}] IS NULL) OR ([{nameof(TrackedOrder.CancelReasonId)}] IS NULL AND [{nameof(TrackedOrder.CancelSystemReason)}] IS NOT NULL))) "
                    + $"OR ([{nameof(TrackedOrder.Status)}] <> {(int)TrackedOrderStatus.Cancelled} AND [{nameof(TrackedOrder.CancelReasonId)}] IS NULL AND [{nameof(TrackedOrder.CancelSystemReason)}] IS NULL AND [{nameof(TrackedOrder.CancelNote)}] IS NULL)"
            );
            // "Kalan tahsilat" is held by a WhatsApp order paid by bank transfer, and by no other: a web order never, whatever
            // its method. A null method is no transfer: ISNULL keeps both branches from reading UNKNOWN, which a CHECK lets pass.
            table.HasCheckConstraint(
                "CK_TrackedOrders_RemainingCollection",
                $"([{nameof(TrackedOrder.Channel)}] = {(int)OrderChannel.WhatsApp} AND ISNULL([{nameof(TrackedOrder.PaymentMethod)}], 0) = {(int)OrderPaymentMethod.BankTransfer} AND [{nameof(TrackedOrder.RemainingCollection)}] IS NOT NULL AND [{nameof(TrackedOrder.RemainingCollection)}] >= 0 AND [{nameof(TrackedOrder.RemainingCollection)}] <= [{nameof(TrackedOrder.Total)}]) "
                    + $"OR ((ISNULL([{nameof(TrackedOrder.PaymentMethod)}], 0) <> {(int)OrderPaymentMethod.BankTransfer} OR [{nameof(TrackedOrder.Channel)}] <> {(int)OrderChannel.WhatsApp}) AND [{nameof(TrackedOrder.RemainingCollection)}] IS NULL)"
            );
            // DHL's step, sentence and the moment they changed are held exactly while the order holds DHL's parcel, and that
            // parcel has a tracking number on the order: tying writes them all, "Eşleşmeyi kaldır" clears them all.
            table.HasCheckConstraint(
                "CK_TrackedOrders_DhlParcel",
                $"([{nameof(TrackedOrder.DhlParcelId)}] IS NULL AND [{nameof(TrackedOrder.CarrierStep)}] IS NULL AND [{nameof(TrackedOrder.CarrierStatusText)}] IS NULL AND [{nameof(TrackedOrder.CarrierStatusAt)}] IS NULL) "
                    + $"OR ([{nameof(TrackedOrder.DhlParcelId)}] IS NOT NULL AND [{nameof(TrackedOrder.CarrierStep)}] IS NOT NULL AND [{nameof(TrackedOrder.CarrierStatusAt)}] IS NOT NULL AND [{nameof(TrackedOrder.TrackingNumber)}] IS NOT NULL)"
            );
            // A call-back's note goes with its day: none without one, and never an empty one (the domain nulls a blank).
            table.HasCheckConstraint(
                "CK_TrackedOrders_CallBackNote",
                $"[{nameof(TrackedOrder.CallBackNote)}] IS NULL OR ([{nameof(TrackedOrder.CallBackOn)}] IS NOT NULL AND [{nameof(TrackedOrder.CallBackNote)}] <> N'')"
            );
        });
    }
}
