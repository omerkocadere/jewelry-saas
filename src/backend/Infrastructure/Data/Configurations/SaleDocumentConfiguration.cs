using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Sales;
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

        builder.Property(d => d.ItemsTotal).HasPrecision(18, 2);
        builder.Property(d => d.TendersTotal).HasPrecision(18, 2);
        builder.Property(d => d.CurrentAccountAmount).HasPrecision(18, 2);

        // Fine gold at three decimals, deliberately unlike the (9,2) scale-reading rule: this is a
        // product of weight and fineness, not something anyone weighed.
        builder.Property(d => d.PureGoldOut).HasPrecision(12, 3);
        builder.Property(d => d.PureGoldIn).HasPrecision(12, 3);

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
