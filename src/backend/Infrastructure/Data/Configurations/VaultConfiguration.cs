using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultConfiguration : IEntityTypeConfiguration<Vault>
{
    public void Configure(EntityTypeBuilder<Vault> builder)
    {
        builder.Property(v => v.Name).HasMaxLength(100).IsRequired();
        builder.Property(v => v.Code).HasMaxLength(20);
        builder.Property(v => v.Description).HasMaxLength(500);

        // Unique per tenant, not per store: staff talk about "A deposu" across the whole shop, and two
        // drawers with one name in two branches is a transfer nobody can address out loud. Filtered on
        // IsDeleted so a name frees up when its drawer is removed.
        builder.HasIndex(v => new { v.TenantId, v.Name }).IsUnique().HasFilter("[IsDeleted] = 0");

        // The store filter on the vault list, and the store-scoped roles' own view of it.
        builder.HasIndex(v => new { v.TenantId, v.StoreId });

        builder
            .HasOne(v => v.Store)
            .WithMany()
            .HasForeignKey(v => v.StoreId)
            // A store with drawers cannot be deleted out from under them: the balances would survive
            // with nowhere to be, and the movements that explain them would go.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
