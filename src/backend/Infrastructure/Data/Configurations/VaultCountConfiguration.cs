using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultCountConfiguration : IEntityTypeConfiguration<VaultCount>
{
    public void Configure(EntityTypeBuilder<VaultCount> builder)
    {
        builder.Property(c => c.Notes).HasMaxLength(1000);

        // At most one open sheet per drawer, in the database rather than in a handler: two sheets open
        // at once are two people counting a moving target, and whichever closes second writes an
        // adjustment against a balance the first already corrected. A check-then-insert loses that
        // race; a filtered unique index does not.
        builder
            .HasIndex(c => c.VaultId)
            .HasFilter($"[{nameof(VaultCount.Status)}] = {(int)VaultCountStatus.Open}")
            .IsUnique();

        // "This drawer's counts, newest first" — the history screen.
        builder.HasIndex(c => new { c.VaultId, c.StartedAt });

        builder.HasOne(c => c.Vault).WithMany().HasForeignKey(c => c.VaultId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.Lines).WithOne().HasForeignKey(l => l.VaultCountId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class VaultCountLineConfiguration : IEntityTypeConfiguration<VaultCountLine>
{
    public void Configure(EntityTypeBuilder<VaultCountLine> builder)
    {
        builder.Ignore(l => l.Asset);

        builder.Property(l => l.ExpectedQuantity).HasPrecision(18, 2);
        builder.Property(l => l.CountedQuantity).HasPrecision(18, 2);
        builder.Property(l => l.AppliedDifference).HasPrecision(18, 2);

        // One line per valuable on a sheet — a drawer that shows çeyrek twice is a sheet nobody can add
        // up. HasFilter(null) for the same reason as VaultBalance: without it EF's default
        // "WHERE <col> IS NOT NULL" matches nothing here, because every row leaves two of the three
        // discriminators null, and the index would constrain nothing at all.
        builder
            .HasIndex(l => new
            {
                l.VaultCountId,
                l.Kind,
                l.Currency,
                l.Purity,
                l.GoldCoinId,
            })
            .IsUnique()
            .HasFilter(null);
    }
}
