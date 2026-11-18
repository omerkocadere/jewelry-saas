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

        // An assignment carries its drawer's tenant and is held to it by the pair. Optional at the EF model level
        // only: the drawer carries the soft-delete filter, and an optional relationship keeps an Include from the
        // assignment a LEFT JOIN, so a closed drawer's assignments are not dropped. Both columns stay NOT NULL.
        // → docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md
        builder
            .HasOne(vu => vu.Vault)
            .WithMany(v => v.AssignedUsers)
            .HasForeignKey(vu => new { vu.TenantId, vu.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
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
