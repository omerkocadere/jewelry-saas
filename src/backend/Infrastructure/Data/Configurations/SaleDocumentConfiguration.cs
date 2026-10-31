using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SaleDocumentConfiguration : IEntityTypeConfiguration<SaleDocument>
{
    public void Configure(EntityTypeBuilder<SaleDocument> builder)
    {
        builder.Ignore(d => d.Totals);

        builder.Property(d => d.DocumentNo).HasMaxLength(SaleDocumentNumber.MaxLength).IsRequired();
        builder.Property(d => d.SellerFullName).HasMaxLength(200).IsRequired();
        builder.Property(d => d.CancelledByFullName).HasMaxLength(200);
        builder.Property(d => d.Notes).HasMaxLength(1000);

        // (18,3), because this one column holds either money or fine grams depending on the register
        // the debt was carried in — lira to the kuruş, grams to the milligram. Two columns would be
        // one per unit with the other always null, and a reader would have to know which to trust.
        builder.Property(d => d.CurrentAccountUnitAmount).HasPrecision(18, 3);

        // Lira, so an existing fiş reads as what it was: every one of them carried its residual in the
        // document's own money, because grams were not an option when it was written. HasSentinel is
        // required alongside, or the CLR default (0 — not a member of the enum at all) becomes
        // unsettable and EF warns.
        builder
            .Property(d => d.CurrentAccountUnit)
            .HasDefaultValue(SettlementUnit.TRY)
            .HasSentinel(SettlementUnit.TRY);

        // A gram rate needs the figures; the kuruş matter less than the scale does.
        builder.Property(d => d.CurrentAccountRate).HasPrecision(18, 4);

        // Fine gold at three decimals, deliberately unlike the (9,2) scale-reading rule: this is a
        // product of weight and fineness, not something anyone weighed.
        builder.Property(d => d.PureGoldOut).HasPrecision(12, 3);
        builder.Property(d => d.PureGoldIn).HasPrecision(12, 3);

        // The seals, at the same (18,4) as every other rate on this document.
        builder.Property(d => d.PureGoldRate).HasPrecision(18, 4);
        builder.Property(d => d.PureSilverRate).HasPrecision(18, 4);

        // The enum, stored as an int. No default: an older row has no rate, and so no source either.
        builder.Property(d => d.PureGoldRateSource).HasConversion<int>();

        // What the residual came to in the document's own metal. Signed, and (12,3) like every other
        // fine-gram figure.
        builder.Property(d => d.CurrentAccountFineValue).HasPrecision(12, 3);

        // The fiş's value in lira and the threshold it was judged against — kept so an audit can say what the
        // threshold was that day and what the fiş came to.
        builder.Property(d => d.IdentificationAmountTry).HasPrecision(18, 2);
        builder.Property(d => d.IdentificationThresholdTry).HasPrecision(18, 2);
        builder
            .HasOne<IdentityVerification>()
            .WithMany()
            .HasForeignKey(d => new { d.TenantId, d.IdentityVerificationId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Gold, so an existing fiş reads as what it was: every one of them predates the silver and
        // fixed-cost registers. HasSentinel alongside, or the CLR default (0, not a member at all)
        // becomes unsettable and EF warns.
        builder.Property(d => d.Kind).HasDefaultValue(SaleKind.Gold).HasSentinel(SaleKind.Gold);

        // One row per unit, keyed by the document and the unit itself: a fiş earns one figure in any
        // given register, so the pair is the natural identity and makes the rows immutable members of
        // the document rather than things that could be moved between fişler.
        builder.OwnsMany(
            d => d.Profits,
            profits =>
            {
                profits.ToTable("SaleDocumentProfits");
                // The fiş's tenant, in the key to the fiş. A profit is read only with its fiş, whose filter is
                // therefore its own; the column is for the table, which holds a tenant's rows like any other.
                profits.Property<int>(nameof(SaleDocument.TenantId));
                profits
                    .WithOwner()
                    .HasForeignKey(nameof(SaleDocument.TenantId), "SaleDocumentId")
                    .HasPrincipalKey(d => new { d.TenantId, d.Id });
                profits.HasKey("SaleDocumentId", nameof(SaleProfitAmount.Unit));

                // (18,3): has to the milligram, money to the kuruş, in one column — the same reason
                // CurrentAccountUnitAmount is written this way.
                profits.Property(p => p.Amount).HasPrecision(18, 3);
            }
        );

        // The number is on the customer's paper copy — it has to find exactly one document.
        builder.HasIndex(d => new { d.TenantId, d.DocumentNo }).IsUnique();

        // One fiş per rate lock (one per basket), so a request sent twice cannot write two. Filtered: a fiş
        // written before the column existed carries none.
        builder.HasIndex(d => new { d.TenantId, d.RateLockId }).IsUnique().HasFilter("[RateLockId] IS NOT NULL");

        // The list screen and every daily total: this tenant, newest first.
        //
        // Covering for the sales report, whose every aggregation reads each completed fiş of a window
        // beside its lines and needs these six columns of it. Measured on 20.000 fişler: the report's
        // unbounded daily grouping read 958 pages of this table without the INCLUDE list — the whole
        // clustered index, notes and all — and 143 with it.
        builder
            .HasIndex(d => new { d.TenantId, d.OccurredAt })
            .IncludeProperties(d => new
            {
                d.Status,
                d.StoreId,
                d.Kind,
                d.Currency,
                d.SellerId,
                d.SellerFullName,
            });

        // "What has this customer bought" — the 360 screen's sales tab — and "earlier fişler of this customer, of the
        // same side, not yet identified", the linked-transaction question. The old (TenantId, CounterpartyId) index is
        // this one's prefix and was dropped with it: every seek it served is a seek here.
        builder
            .HasIndex(d => new
            {
                d.TenantId,
                d.CounterpartyId,
                d.OccurredAt,
            })
            .HasFilter("[CounterpartyId] IS NOT NULL")
            .IncludeProperties(d => new
            {
                d.Status,
                d.IdentificationSide,
                d.IdentificationAmountTry,
                d.IdentityVerificationId,
                d.DocumentNo,
            });

        // The fişler rung on one drawer: the day's takings by tender, and the profit report's drawer
        // filter.
        builder.HasIndex(d => new { d.VaultId, d.OccurredAt });

        builder.Property(d => d.RowVersion).IsRowVersion();

        builder
            .HasOne<Store>()
            .WithMany()
            .HasForeignKey(d => new { d.TenantId, d.StoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // A drawer is closed, never deleted out from under the documents that explain its contents.
        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(d => new { d.TenantId, d.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Restrict, not SetNull: a customer with documents is soft-deleted, and dropping the link
        // would orphan a debt from the person who owes it.
        builder
            .HasOne<Counterparty>()
            .WithMany()
            .HasForeignKey(d => new { d.TenantId, d.CounterpartyId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Its lines, tenders and profits carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(d => new { d.TenantId, d.Id });
        builder
            .HasMany(d => d.Items)
            .WithOne()
            .HasForeignKey(i => new { i.TenantId, i.SaleDocumentId })
            .HasPrincipalKey(d => new { d.TenantId, d.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasMany(d => d.Tenders)
            .WithOne()
            .HasForeignKey(t => new { t.TenantId, t.SaleDocumentId })
            .HasPrincipalKey(d => new { d.TenantId, d.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
