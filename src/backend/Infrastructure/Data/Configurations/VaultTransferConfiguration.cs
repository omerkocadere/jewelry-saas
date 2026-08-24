using KuyumSmart.Infrastructure.Data.ModelConfiguration;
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

        // One line per valuable. Two lines of "3 çeyrek" and "2 çeyrek" is far more often a double-tap
        // than a deliberate five, and the handler refuses it before this ever fires.
        builder.HasUniqueValuablePerParent(nameof(VaultTransferItem.VaultTransferId));
    }
}
