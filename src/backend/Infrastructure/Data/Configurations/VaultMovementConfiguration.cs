using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultMovementConfiguration : IEntityTypeConfiguration<VaultMovement>
{
    public void Configure(EntityTypeBuilder<VaultMovement> builder)
    {
        // The relationship to its transaction is configured on VaultTransactionConfiguration's side;
        // EF gives its foreign key a plain index, which is what a page reads its movements through.
        // Nothing more is included there: every filter is driven from the indexes below, as measured.
        builder.Ignore(m => m.Asset);
        builder.Property(m => m.Description).HasMaxLength(500);
        builder.Property(m => m.ActorFullName).HasMaxLength(200);

        // A drawer's movements of one type — the history's type filter. It seeks the type and ranges on
        // the date, and hands back the transaction of each match without a lookup, so "the
        // cancellations" costs the cancellations rather than every movement the drawer has.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.MovementType,
                m.OccurredAt,
                m.Id,
            })
            .IncludeProperties(m => new { m.VaultTransactionId, m.TenantId });

        // A drawer's movements by person — the history's person filter and its picker. Seeks the
        // person and ranges on the date, and hands back the transaction of each match without a lookup,
        // so "Ayşe's entries" costs hers rather than every movement the drawer has.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.ActorId,
                m.OccurredAt,
                m.Id,
            })
            .IncludeProperties(m => new { m.VaultTransactionId, m.TenantId });

        // A drawer's movements by date: the Kasa card's "last moved" clock, and the history's date
        // filter, which finds the transactions that moved the drawer inside a range — a fiş cancelled
        // today is found by today's reversal. Slim on purpose: the transaction id is all the filter
        // needs back.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.OccurredAt,
                m.Id,
            })
            .IncludeProperties(m => new { m.VaultTransactionId, m.TenantId });

        // "This drawer, this valuable" — the history's asset filter, and the running balance's range. It
        // seeks the valuable and ranges on the date, and hands back the transaction and the quantity of
        // each match without a lookup, so a filter on a rarely-moved valuable costs its own few rows
        // rather than the drawer's history.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.Kind,
                m.Currency,
                m.Purity,
                m.GoldCoinId,
                m.OccurredAt,
                m.Id,
            })
            .IncludeProperties(m => new
            {
                m.VaultTransactionId,
                m.MovementType,
                m.Quantity,
                m.TenantId,
            });

        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(m => new { m.TenantId, m.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            // The ledger outlives the drawer's usefulness. A drawer is closed, never deleted out from
            // under the movements that explain where its contents went.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
