using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data.ModelConfiguration;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultCountConfiguration : IEntityTypeConfiguration<VaultCount>
{
    public void Configure(EntityTypeBuilder<VaultCount> builder)
    {
        builder.Property(c => c.Notes).HasMaxLength(1000);

        // At most one open sheet per drawer, in the database rather than in a handler: two sheets open
        // at once are two people counting the same drawer, and the tenant is left with two different
        // answers to one question. A check-then-insert loses that race; a filtered unique index does
        // not.
        builder
            .HasIndex(c => c.VaultId)
            .HasFilter($"[{nameof(VaultCount.Status)}] = {(int)VaultCountStatus.Open}")
            .IsUnique();

        // "This drawer's counts, newest first" — the history screen.
        builder.HasIndex(c => new { c.VaultId, c.StartedAt });

        builder
            .HasOne(c => c.Vault)
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Its lines carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(c => new { c.TenantId, c.Id });
        builder
            .HasMany(c => c.Lines)
            .WithOne()
            .HasForeignKey(l => new { l.TenantId, l.VaultCountId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class VaultCountLineConfiguration : IEntityTypeConfiguration<VaultCountLine>
{
    public void Configure(EntityTypeBuilder<VaultCountLine> builder)
    {
        builder.Ignore(l => l.Asset);

        // One line per valuable on a sheet — a drawer that shows çeyrek twice is a sheet nobody can
        // add up.
        builder.HasUniqueValuablePerParent(nameof(VaultCountLine.VaultCountId));
    }
}
