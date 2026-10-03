using KuyumSmart.Domain.Invoicing;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        // The table keeps its first name until the migration that gives an invoice a second source renames it.
        builder.ToTable("OrderInvoices");

        builder.Property(i => i.ExternalOrderId).HasMaxLength(Invoice.ExternalOrderIdMaxLength);
        builder.Property(i => i.SourceNumber).HasMaxLength(64);
        builder.Property(i => i.InvoiceNumber).HasMaxLength(32);
        builder.Property(i => i.ViewUrl).HasMaxLength(1000);
        builder.Property(i => i.ErrorCode).HasMaxLength(Invoice.ErrorCodeMaxLength);
        builder.Property(i => i.ErrorMessage).HasMaxLength(Invoice.ErrorMessageMaxLength);

        builder.Property(i => i.LaborSharePercent).HasPrecision(5, 2);
        builder.Property(i => i.VatPercent).HasPrecision(5, 2);

        // What was issued, as it was: the seller, the carrier and the products are a snapshot nobody queries into, so each
        // is one JSON column rather than columns and a child table.
        builder.ComplexProperty(
            i => i.Seller,
            seller =>
            {
                seller.ToJson();
                InvoicingSettingsConfiguration.ConfigureSeller(seller);
            }
        );
        builder.ComplexProperty(
            i => i.Carrier,
            carrier =>
            {
                carrier.ToJson();
                InvoicingSettingsConfiguration.ConfigureCarrier(carrier);
            }
        );
        builder.ComplexCollection(i => i.Items, items => items.ToJson());

        // Gathered from the figures on every read, never stored.
        builder.Ignore(i => i.Plan);
        builder.Ignore(i => i.IsUnresolved);
        builder.Ignore(i => i.SourceKind);

        builder.Property(i => i.RowVersion).IsRowVersion();

        // The claim: one invoice per order per mode. Two taps, two tabs, or a tap racing the automatic run — the second
        // insert fails here, before anything reaches PayFlex. The mode is part of it so a demo's invoice never stands in
        // the way of a live one. Leads with TenantId, so it also serves the tenant filter.
        builder.HasIndex(i => new { i.TenantId, i.Channel, i.ExternalOrderId, i.Mode }).IsUnique();

        // The automatic run asks after every unsettled invoice, across shops, in two halves (InvoiceAutoIssueRun.Unsettled)
        // — a filter cannot hold an OR. Both stay small: a row leaves its index once it settles. The second is named:
        // on TenantId alone, unnamed, it would be the tenant filter's own index.
        builder.HasIndex(i => new { i.TenantId, i.Status }).HasFilter("[Status] IN (1, 2)");
        builder
            .HasIndex(i => i.TenantId, "IX_OrderInvoices_TenantId_LiveNotRecorded")
            .HasFilter("[Status] = 3 AND [Mode] = 3 AND [ChannelRecordedAt] IS NULL");

        // A shop's orders left without an invoice — refused or unissuable — newest first, for the owner's list.
        builder.HasIndex(i => new { i.TenantId, i.Mode, i.Created }).HasFilter("[Status] IN (4, 5)");
    }
}
