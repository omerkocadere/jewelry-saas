using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Sales;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    /// <summary>The check that an invoice is for an order or for a fiş — never both, never neither.</summary>
    public const string OneSourceConstraint = "CK_Invoices_OneSource";

    /// <summary>The check that a row marked as invoiced elsewhere — and only such a row — keeps what it was before.</summary>
    public const string ElsewhereKeepsItsStatusConstraint = "CK_Invoices_ElsewhereKeepsItsStatus";

    /// <summary>The foreign key from an invoice to the fiş it is for.</summary>
    public const string SaleDocumentForeignKey = "FK_Invoices_SaleDocuments_TenantId_SaleDocumentId";

    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        // One source, written twice — the domain only makes one through InvoiceSource's two factories, and the table
        // refuses a row from anywhere else that names both, or neither.
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                OneSourceConstraint,
                "([SaleDocumentId] IS NOT NULL AND [ExternalOrderId] IS NULL AND [Channel] IS NULL)"
                    + " OR ([SaleDocumentId] IS NULL AND [ExternalOrderId] IS NOT NULL AND [Channel] IS NOT NULL)"
            );

            // An undo puts the row back as it was, so the row marked as invoiced elsewhere must know it: refused (4),
            // unissuable (5) or held (7). Any other row has nothing to go back to.
            table.HasCheckConstraint(
                ElsewhereKeepsItsStatusConstraint,
                "([Status] = 6 AND [StatusBeforeElsewhere] IN (4, 5, 7)) OR ([Status] <> 6 AND [StatusBeforeElsewhere] IS NULL)"
            );
        });

        builder.Property(i => i.ExternalOrderId).HasMaxLength(Invoice.ExternalOrderIdMaxLength);
        builder.Property(i => i.SourceNumber).HasMaxLength(Invoice.SourceNumberMaxLength);
        builder.Property(i => i.InvoiceNumber).HasMaxLength(Invoice.InvoiceNumberMaxLength);

        // The number reversed, for the Faturalar search box: an ending typed there is a prefix of this (InvoiceNumberSearch).
        // Stored, so the index below holds it; a shadow property, because nothing but that search ever reads it.
        builder
            .Property<string>(InvoiceNumberSearch.ReversedNumberColumn)
            .HasMaxLength(Invoice.InvoiceNumberMaxLength)
            .HasComputedColumnSql("REVERSE([InvoiceNumber])", stored: true);
        builder.Property(i => i.ViewUrl).HasMaxLength(1000);
        builder.Property(i => i.ErrorCode).HasMaxLength(Invoice.ErrorCodeMaxLength);
        builder.Property(i => i.ErrorMessage).HasMaxLength(Invoice.ErrorMessageMaxLength);

        builder.Property(i => i.LaborSharePercent).HasPrecision(5, 2);
        builder.Property(i => i.VatPercent).HasPrecision(5, 2);

        // A fiş is never deleted — a mistake is cancelled — and it must not be deleted from under its invoice either:
        // the invoice exists at GİB whatever becomes of the row it was cut for.
        builder
            .HasOne<SaleDocument>()
            .WithMany()
            .HasForeignKey(i => new { i.TenantId, i.SaleDocumentId })
            .HasPrincipalKey(d => new { d.TenantId, d.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(SaleDocumentForeignKey);

        // What was issued, as it was: the seller, the carrier and what was sold are a snapshot nobody queries into, so
        // each is one JSON column rather than columns and a child table.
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
        builder.Ignore(i => i.NeedsClosureWarning);
        builder.Ignore(i => i.InClosureTab);
        builder.Ignore(i => i.SourceKind);

        builder.Property(i => i.RowVersion).IsRowVersion();

        // The claim: one invoice per sale per mode. Two taps, two tabs, or a tap racing the automatic run — the second
        // insert fails here, before anything reaches PayFlex. The mode is part of it so a demo's invoice never stands in
        // the way of a live one. One index per source, each filtered to its own rows: SQL Server holds two NULLs equal,
        // so unfiltered, every fiş in a mode would be "the same order". Both lead with TenantId, so they also serve the
        // tenant filter.
        builder
            .HasIndex(i => new
            {
                i.TenantId,
                i.Channel,
                i.ExternalOrderId,
                i.Mode,
            })
            .IsUnique()
            .HasFilter("[ExternalOrderId] IS NOT NULL");
        builder
            .HasIndex(i => new
            {
                i.TenantId,
                i.SaleDocumentId,
                i.Mode,
            })
            .IsUnique()
            .HasFilter("[SaleDocumentId] IS NOT NULL");

        // The automatic run asks after every unsettled invoice, across tenants, in two halves (InvoiceAutoIssueRun.Unsettled)
        // — a filter cannot hold an OR. Both stay small: a row leaves its index once it settles. The second is named:
        // on TenantId alone, unnamed, it would be the tenant filter's own index. It is an order's alone — only an
        // order's invoice is ever recorded in a channel.
        builder.HasIndex(i => new { i.TenantId, i.Status }).HasFilter("[Status] IN (1, 2)");
        builder
            .HasIndex(i => i.TenantId, "IX_Invoices_TenantId_LiveNotRecorded")
            .HasFilter("[Status] = 3 AND [Mode] = 3 AND [ChannelRecordedAt] IS NULL AND [ExternalOrderId] IS NOT NULL");

        // A tenant's orders left without an invoice — refused or unissuable — latest attempt first, for the owner's
        // list: the clock its period and its order are read by (GetUnresolvedOrderInvoicesQuery), which a retry moves.
        // A fiş left without one is seen on the fiş itself, and is not in it.
        builder
            .HasIndex(i => new
            {
                i.TenantId,
                i.Mode,
                i.AttemptedAt,
            })
            .HasFilter("[Status] IN (4, 5) AND [ExternalOrderId] IS NOT NULL");

        // The "İptal / İade" tab: orders the channel cancelled or refunded whose invoice (sent or issued) the owner has
        // not dealt with yet, newest closure first. Filtered to exactly those rows, so it stays as small as the owner's
        // to-do list.
        builder
            .HasIndex(
                i => new
                {
                    i.TenantId,
                    i.Mode,
                    i.ChannelClosedAt,
                },
                "IX_Invoices_TenantId_Mode_UnhandledClosures"
            )
            .HasFilter("[ChannelClosure] IS NOT NULL AND [ClosureHandledAt] IS NULL AND [Status] IN (2, 3)");

        // The order number typed into the search box of the two tabs above: a prefix match (LIKE 'term%') this can answer.
        builder.HasIndex(i => new { i.TenantId, i.SourceNumber });

        // The invoice number typed into the Faturalar search box — its ending, a prefix of the reversed column. Not
        // filtered to numbered rows: SQL Server refuses a computed column in an index's filter, and one on InvoiceNumber
        // would not be used, since the search's predicate names only the reversed column.
        builder.HasIndex(nameof(Invoice.TenantId), InvoiceNumberSearch.ReversedNumberColumn);

        // What the tenant invoiced over a period — the dashboard's count and total (GetInvoicePulseQuery). Covering,
        // so the read never visits the row: an invoice's row carries its items and both parties as JSON, and a range
        // of them fetched for six numbers is the whole table read to answer a line of text. Filtered to rows that
        // have an issue date, which is every row the read can see: SQL's `NULL >= x` is UNKNOWN.
        builder
            .HasIndex(i => new { i.TenantId, i.IssuedAt })
            .IncludeProperties(i => new
            {
                i.Status,
                i.Mode,
                i.Total,
                i.SaleDocumentId,
                i.Channel,
                i.ExternalOrderId,
            })
            .HasFilter("[IssuedAt] IS NOT NULL");
    }
}
