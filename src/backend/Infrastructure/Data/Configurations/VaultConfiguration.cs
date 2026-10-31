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

        // Every vault that existed before bank accounts did is a drawer. The sentinel is the same
        // member, so a drawer relies on the database default and only a bank account writes the column
        // — which is also what backfills the rows already there.
        builder.Property(v => v.Kind).HasDefaultValue(VaultKind.Drawer).HasSentinel(VaultKind.Drawer);

        // As long as an IBAN gets — 34 characters, the ISO ceiling, same as the column it replaces.
        builder.Property(v => v.Iban).HasMaxLength(34);

        // Unique per tenant, not per store: staff talk about "A deposu" across the whole tenant, and two
        // drawers with one name in two branches is a transfer nobody can address out loud. Filtered on
        // IsDeleted so a name frees up when its drawer is removed.
        builder.HasIndex(v => new { v.TenantId, v.Name }).IsUnique().HasFilter("[IsDeleted] = 0");

        // The store filter on the vault list, and the store-scoped roles' own view of it. Bank accounts
        // carry a null here and fall out of every narrowing written as an equality — which is the rule
        // the tenant wanted, since only an admin has no store.
        builder.HasIndex(v => new { v.TenantId, v.StoreId });

        // The platform's profit report reaches every live vault through this (GetProfitReportQuery): 2 logical reads on
        // KuyumSmartTest, 3 for the table without it (#239).
        builder.HasIndex(v => v.IsDeleted);

        // One kasa per store. Named, so it is a second index over the same two columns rather than a
        // reconfiguration of the plain one above — which every store-filtered vault read seeks on and
        // which must keep indexing every drawer. Filtered on IsDeleted as the name index is, so a
        // deleted store's kasa does not stand in the way of anything.
        builder
            .HasIndex(v => new { v.TenantId, v.StoreId }, "IX_Vaults_StoreDefault")
            .IsUnique()
            .HasFilter("[IsStoreDefault] = 1 AND [IsDeleted] = 0");

        // Its assignees (VaultUserConfiguration) carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(v => new { v.TenantId, v.Id });

        builder
            .HasOne(v => v.Store)
            .WithMany()
            // Optional: a bank account stands in no branch. A drawer's own store is required by
            // Vault.OpenDrawer, which is the only way to make one.
            .HasForeignKey(v => new { v.TenantId, v.StoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .IsRequired(false)
            // A store with drawers cannot be deleted out from under them: the balances would survive
            // with nowhere to be, and the movements that explain them would go.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
