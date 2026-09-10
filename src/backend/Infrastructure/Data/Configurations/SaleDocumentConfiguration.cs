using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Stores;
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

        // The seal, at the same (18,4) as every other rate on this document.
        builder.Property(d => d.PureGoldRate).HasPrecision(18, 4);

        // The enum, stored as an int. No default: an older row has no rate, and so no source either.
        builder.Property(d => d.PureGoldRateSource).HasConversion<int>();

        builder.Property(d => d.CostPureGold).HasPrecision(12, 3);
        builder.Property(d => d.TargetPureGold).HasPrecision(12, 3);
        builder.Property(d => d.RealizedPureGold).HasPrecision(12, 3);
        builder.Property(d => d.ItemProfitPureGold).HasPrecision(12, 3);
        builder.Property(d => d.DrawerProfitPureGold).HasPrecision(12, 3);
        builder.Property(d => d.TenderProfitPureGold).HasPrecision(12, 3);
        builder.Property(d => d.FinenessSurplusPureGold).HasPrecision(12, 3);

        // Derived from the two above and mapped nowhere — a stored copy would be a third figure that
        // can disagree with them.
        builder.Ignore(d => d.TotalProfitPureGold);

        // The number is on the customer's paper copy — it has to find exactly one document.
        builder.HasIndex(d => new { d.TenantId, d.DocumentNo }).IsUnique();

        // The list screen and every daily total: this tenant, newest first.
        builder.HasIndex(d => new { d.TenantId, d.OccurredAt });

        // "What has this customer bought" — the 360 screen's sales tab.
        builder.HasIndex(d => new { d.TenantId, d.CustomerId }).HasFilter("[CustomerId] IS NOT NULL");

        // The day's takings for one drawer, broken down by tender. Cards and transfers never reach a
        // VaultMovement, so this index is the only way to that number.
        builder.HasIndex(d => new { d.VaultId, d.OccurredAt });

        builder.Property(d => d.RowVersion).IsRowVersion();

        builder.HasOne<Store>().WithMany().HasForeignKey(d => d.StoreId).OnDelete(DeleteBehavior.Restrict);

        // A drawer is closed, never deleted out from under the documents that explain its contents.
        builder.HasOne<Vault>().WithMany().HasForeignKey(d => d.VaultId).OnDelete(DeleteBehavior.Restrict);

        // Restrict, not SetNull: a customer with documents is soft-deleted, and dropping the link
        // would orphan a debt from the person who owes it.
        builder.HasOne<Customer>().WithMany().HasForeignKey(d => d.CustomerId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(d => d.Items).WithOne().HasForeignKey(i => i.SaleDocumentId).OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(d => d.Tenders).WithOne().HasForeignKey(t => t.SaleDocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}
