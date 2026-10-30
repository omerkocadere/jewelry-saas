using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultUserConfiguration : IEntityTypeConfiguration<VaultUser>
{
    public void Configure(EntityTypeBuilder<VaultUser> builder)
    {
        builder.HasKey(vu => new { vu.VaultId, vu.UserId });

        builder.Property(vu => vu.AssignedAt).IsRequired();

        // Optional at the model level only, to silence the mismatched-query-filter warning — the
        // parent carries the tenant filter and this row does not. Same as InventoryStockParticipant.
        // → docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md
        builder
            .HasOne(vu => vu.Vault)
            .WithMany(v => v.AssignedUsers)
            .HasForeignKey(vu => vu.VaultId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasOne(typeof(ApplicationUser), nameof(VaultUser.User))
            .WithMany()
            .HasForeignKey(nameof(VaultUser.UserId))
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // "Which drawers may I work?" is the first question every counter screen asks, and it comes in
        // by user, not by vault.
        builder.HasIndex(vu => vu.UserId);
    }
}
