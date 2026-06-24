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

        builder.Property(p => p.Amount).HasPrecision(18, 2);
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

        // Multiple payments can belong to one period (primary + supplementary payments like upgrade price difference)
        builder
            .HasOne(p => p.Period)
            .WithMany(sp => sp.Payments)
            .HasForeignKey(p => p.SubscriptionPeriodId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
