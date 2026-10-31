using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class StockPurchaseConfiguration : IEntityTypeConfiguration<StockPurchase>
{
    public void Configure(EntityTypeBuilder<StockPurchase> builder)
    {
        // Derived from the id — see StockPurchase.NumberOf.
        builder.Ignore(p => p.Number);

        builder.Property(p => p.RecordedByFullName).HasMaxLength(200).IsRequired();
        builder.Property(p => p.CancelledByFullName).HasMaxLength(200);
        builder.Property(p => p.Notes).HasMaxLength(1000);

        builder.Property(p => p.RowVersion).IsRowVersion();

        // The list screen: this tenant, newest first.
        builder.HasIndex(p => new { p.TenantId, p.OccurredAt });

        // "What have we bought from this workshop" — the list filtered to one supplier.
        builder.HasIndex(p => new { p.TenantId, p.CounterpartyId });

        builder
            .HasOne<Store>()
            .WithMany()
            .HasForeignKey(p => new { p.TenantId, p.StoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // A drawer is closed, never deleted out from under the documents that explain its contents.
        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(p => new { p.TenantId, p.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Restrict: a supplier with purchases is soft-deleted, and dropping the link would orphan a
        // debt from whoever is owed it.
        builder
            .HasOne<Counterparty>()
            .WithMany()
            .HasForeignKey(p => new { p.TenantId, p.CounterpartyId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Its lines carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(p => new { p.TenantId, p.Id });
        builder
            .HasMany(p => p.Lines)
            .WithOne()
            .HasForeignKey(l => new { l.TenantId, l.StockPurchaseId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
