using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CreditLotConfiguration : IEntityTypeConfiguration<CreditLot>
{
    public void Configure(EntityTypeBuilder<CreditLot> builder)
    {
        builder.Property(l => l.PackageNameSnapshot).HasMaxLength(100).IsRequired();

        // Credit balances — decimal so a premium spend (1.5 credits) can leave a fractional balance.
        builder.Property(l => l.InitialCredits).HasPrecision(9, 2);
        builder.Property(l => l.RemainingCredits).HasPrecision(9, 2);

        // SQL Server rowversion optimistic-concurrency token — guards FIFO consumption against double-spend.
        builder.Property(l => l.RowVersion).IsRowVersion();

        // Composite index for the FIFO consumption / balance query:
        // filter by tenant + active status, order by soonest expiry.
        builder.HasIndex(l => new
        {
            l.TenantId,
            l.Status,
            l.ExpiresAt,
        });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);

        // The ledger entries drawn from it carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(l => new { l.TenantId, l.Id });
    }
}
