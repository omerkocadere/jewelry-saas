using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultTransferConfiguration : IEntityTypeConfiguration<VaultTransfer>
{
    public void Configure(EntityTypeBuilder<VaultTransfer> builder)
    {
        builder.Property(t => t.Description).HasMaxLength(500);
        builder.Property(t => t.ReviewNote).HasMaxLength(500);

        // The one list this table exists to serve: "what is waiting on my drawer", newest first.
        builder.HasIndex(t => new { t.TargetVaultId, t.Status });
        builder.HasIndex(t => new { t.SourceVaultId, t.OccurredAt });

        builder
            .HasOne(t => t.SourceVault)
            .WithMany()
            .HasForeignKey(t => t.SourceVaultId)
            // Both ends restrict for the same reason the movements do: a drawer is closed, never
            // deleted out from under the transfers that explain where its contents went.
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(t => t.TargetVault)
            .WithMany()
            .HasForeignKey(t => t.TargetVaultId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.Items).WithOne().HasForeignKey(i => i.VaultTransferId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class VaultTransferItemConfiguration : IEntityTypeConfiguration<VaultTransferItem>
{
    public void Configure(EntityTypeBuilder<VaultTransferItem> builder)
    {
        builder.Ignore(i => i.Asset);

        builder.Property(i => i.Quantity).HasPrecision(18, 2);

        // One line per valuable. Two lines of "3 çeyrek" and "2 çeyrek" is far more often a double-tap
        // than a deliberate five, and the handler refuses it before this ever fires.
        //
        // HasFilter(null) is load-bearing — the same rule as VaultBalance. EF's SQL Server provider
        // adds "WHERE <col> IS NOT NULL" to a unique index over nullable columns by default, and every
        // row here leaves two of the three discriminators null, so that filter matches nothing and the
        // index constrains nothing. Suppressing it gives SQL Server's own rule, which treats NULLs as
        // equal — which is the point.
        builder
            .HasIndex(i => new
            {
                i.VaultTransferId,
                i.Kind,
                i.Currency,
                i.Purity,
                i.GoldCoinId,
            })
            .IsUnique()
            .HasFilter(null);
    }
}
