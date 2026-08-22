using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultMovementConfiguration : IEntityTypeConfiguration<VaultMovement>
{
    public void Configure(EntityTypeBuilder<VaultMovement> builder)
    {
        builder.Ignore(m => m.Asset);

        builder.Property(m => m.Quantity).HasPrecision(18, 2);
        builder.Property(m => m.UnitPrice).HasPrecision(18, 2);
        builder.Property(m => m.Amount).HasPrecision(18, 2);
        builder.Property(m => m.Description).HasMaxLength(500);
        builder.Property(m => m.ActorFullName).HasMaxLength(200);

        // A drawer's history is "this drawer, newest first" — the one query this table exists to serve.
        builder.HasIndex(m => new { m.VaultId, m.OccurredAt });

        // Cancelling a document has to find the movements it produced, to reverse them.
        builder.HasIndex(m => new { m.TenantId, m.SourceKind, m.SourceId }).HasFilter("[SourceId] IS NOT NULL");

        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(m => m.VaultId)
            // The ledger outlives the drawer's usefulness. A drawer is closed, never deleted out from
            // under the movements that explain where its contents went.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
