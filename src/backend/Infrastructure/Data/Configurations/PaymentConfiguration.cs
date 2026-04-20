using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.Property(p => p.Amount).HasPrecision(18, 2);
        builder.Property(p => p.TransactionReference).HasMaxLength(200);
        builder.Property(p => p.InvoiceUrl).HasMaxLength(500);
        builder.Property(p => p.Notes).HasMaxLength(1000);

        builder.HasIndex(p => new { p.TenantId, p.PaidAt });
        builder.HasIndex(p => p.TransactionReference);

        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Multiple payments can belong to one period (primary + supplementary payments like upgrade price difference)
        builder
            .HasOne(p => p.Period)
            .WithMany(sp => sp.Payments)
            .HasForeignKey(p => p.SubscriptionPeriodId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
