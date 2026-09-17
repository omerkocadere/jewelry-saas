using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultMovementConfiguration : IEntityTypeConfiguration<VaultMovement>
{
    public void Configure(EntityTypeBuilder<VaultMovement> builder)
    {
        builder.Ignore(m => m.Asset);

        // A hand-typed movement has no source and every other movement has one. The drawer's history
        // groups by that pair (TransactionKeys), so a row breaking it would split one transaction in
        // two and draw an empty block; the factory refuses it, and this keeps anything else from
        // writing it either.
        builder.ToTable(table =>
            table.HasCheckConstraint(
                "CK_VaultMovements_ManualHasNoSource",
                $"([SourceKind] = {(int)VaultSourceKind.Manual} AND [SourceId] IS NULL)"
                    + $" OR ([SourceKind] <> {(int)VaultSourceKind.Manual} AND [SourceId] IS NOT NULL)"
            )
        );
        builder.Property(m => m.Description).HasMaxLength(500);
        builder.Property(m => m.ActorFullName).HasMaxLength(200);

        // A drawer's history, a transaction at a time — the read this table exists to serve. The key
        // is the page query's GROUP BY in order, so the drawer is one seek and every group arrives
        // already sorted with its earliest movement first; a filter's semi-join seeks the same key per
        // group. The includes are every column a filter or the tenant filter reads, so neither side
        // leaves the index to find out what a movement was. See TransactionKeys.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.SourceKind,
                m.SourceId,
                m.OccurredAt,
            })
            .IncludeProperties(m => new
            {
                m.MovementType,
                m.Kind,
                m.Currency,
                m.Purity,
                m.GoldCoinId,
                m.TenantId,
            });

        // A drawer's movements by date: the Kasa card's "last moved" clock, and the hand-typed rows of
        // an unfiltered history, which the page query reads newest first and which carry no source.
        // Slim on purpose — the transaction read above carries the valuable columns.
        builder
            .HasIndex(m => new
            {
                m.VaultId,
                m.OccurredAt,
                m.Id,
            })
            .IncludeProperties(m => new { m.SourceId, m.TenantId });

        // Cancelling a document has to find the movements it produced, to reverse them.
        builder
            .HasIndex(m => new
            {
                m.TenantId,
                m.SourceKind,
                m.SourceId,
            })
            .HasFilter("[SourceId] IS NOT NULL");

        // "This drawer, this valuable" — the history's asset filter. It seeks the valuable and ranges
        // on the date, and hands the transaction read the source of each match without a lookup, so a
        // filter on a rarely-moved valuable costs its own few rows rather than the drawer's history.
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
                m.SourceKind,
                m.SourceId,
                m.MovementType,
                m.TenantId,
            });

        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(m => m.VaultId)
            // The ledger outlives the drawer's usefulness. A drawer is closed, never deleted out from
            // under the movements that explain where its contents went.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
