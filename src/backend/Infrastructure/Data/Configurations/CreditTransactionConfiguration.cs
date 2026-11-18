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

        // Signed credit delta — decimal so a premium spend records a fractional movement (e.g. -1.5).
        builder.Property(t => t.Amount).HasPrecision(9, 2);

        // Ledger is queried per tenant, newest first.
        builder.HasIndex(t => new { t.TenantId, t.Created });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(t => t.TenantId).OnDelete(DeleteBehavior.Restrict);

        // No inverse collection on CreditLot — no query ever needs a lot loaded together with its transactions.
        // The one-way Lot navigation exists only so a not-yet-saved lot can be referenced by entity
        // (CreditTransaction.Create(tenantId, lot, ...)), letting EF resolve the FK after a single SaveChanges
        // instead of requiring a round-trip to read back the lot's generated Id first.
        builder
            .HasOne(t => t.Lot)
            .WithMany()
            .HasForeignKey(t => new { t.TenantId, t.LotId })
            .HasPrincipalKey(l => new { l.TenantId, l.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
