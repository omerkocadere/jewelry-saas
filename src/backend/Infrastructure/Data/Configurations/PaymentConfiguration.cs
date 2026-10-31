using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        // Discriminator for the unified money journal. Defaults to Subscription (0), which also
        // backfills every pre-existing row to Subscription. Zero-valued default ⇒ no EF sentinel warning.
        builder.Property(p => p.Purpose).HasDefaultValue(PaymentPurpose.Subscription);
        builder.Property(p => p.TransactionReference).HasMaxLength(200);
        builder.Property(p => p.InvoiceUrl).HasMaxLength(500);
        builder.Property(p => p.Notes).HasMaxLength(1000);

        builder.HasIndex(p => new { p.TenantId, p.PaidAt });

        // Filtered unique index: prevents duplicate payments via the same TransactionReference
        // within a tenant, while allowing many cash/manual payments without a reference (NULL).
        builder
            .HasIndex(p => new { p.TenantId, p.TransactionReference })
            .IsUnique()
            .HasFilter("[TransactionReference] IS NOT NULL");

        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Multiple payments can belong to one period (primary + supplementary payments like upgrade price difference).
        // Held to the period's tenant by the pair, so the database cannot set the key null on delete: SQL Server would
        // null the payment's TenantId with it. Nothing deletes a period; were one deleted with its payments loaded, EF
        // would null only SubscriptionPeriodId, and a period with payments not loaded is refused.
        builder
            .HasOne(p => p.Period)
            .WithMany(sp => sp.Payments)
            .HasForeignKey(p => new { p.TenantId, p.SubscriptionPeriodId })
            .HasPrincipalKey(sp => new { sp.TenantId, sp.Id })
            .OnDelete(DeleteBehavior.ClientSetNull);
    }
}
