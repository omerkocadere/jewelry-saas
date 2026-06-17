using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CreditTransactionConfiguration : IEntityTypeConfiguration<CreditTransaction>
{
    public void Configure(EntityTypeBuilder<CreditTransaction> builder)
    {
        builder.Property(t => t.Reference).HasMaxLength(200);
        builder.Property(t => t.Description).HasMaxLength(1000);

        // Ledger is queried per tenant, newest first.
        builder.HasIndex(t => new { t.TenantId, t.Created });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(t => t.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Loose FK to the lot the movement applied to (no navigation; lots are never hard-deleted).
        builder.HasOne<CreditLot>().WithMany().HasForeignKey(t => t.LotId).OnDelete(DeleteBehavior.Restrict);
    }
}
