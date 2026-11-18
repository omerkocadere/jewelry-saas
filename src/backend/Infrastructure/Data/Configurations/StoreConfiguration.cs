using KuyumSmart.Domain.Stores;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for Store entity.
/// </summary>
public sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        // String properties
        builder.Property(s => s.Name).HasMaxLength(200);
        builder.Property(s => s.Description).HasMaxLength(1000);

        // Composite index for the primary tenant-scoped store list query (ORDER BY Name within tenant).
        // (TenantId, Name) allows SQL Server to seek by TenantId and return rows in Name order
        // without a sort operator — eliminates the key lookup + sort that the standalone index requires.
        // No SuperAdmin standalone (Name) index needed: SuperAdmin navigates stores through Tenants,
        // never issues a cross-tenant store-name search.
        builder.HasIndex(s => new { s.TenantId, s.Name });

        // The platform's store count (GetDashboardStatisticsQuery) seeks this: 2 logical reads on KuyumSmartTest, 3 for
        // the table without it (#239).
        builder.HasIndex(s => s.IsDeleted);

        // Everything a branch holds — its pieces, drawers, counts, fişler, purchases, transfers and screens — carries
        // this tenant and is held to it by the pair.
        builder.HasAlternateKey(s => new { s.TenantId, s.Id });

        // Configure Products relationship
        builder
            .HasMany(s => s.Products)
            .WithOne(p => p.Store)
            .HasForeignKey(p => new { p.TenantId, p.StoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade
    }
}
