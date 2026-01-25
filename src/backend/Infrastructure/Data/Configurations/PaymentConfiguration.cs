using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for Payment entity.
/// Configures payment tracking, transaction references, and indexes.
/// </summary>
public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.Property(p => p.TenantId).IsRequired();
        builder.Property(p => p.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(p => p.PaidAt).IsRequired();
        builder.Property(p => p.PaymentMethod).HasConversion<int>().IsRequired();
        builder.Property(p => p.TransactionReference).HasMaxLength(200);
        builder.Property(p => p.InvoiceUrl).HasMaxLength(500);
        builder.Property(p => p.Notes).HasMaxLength(1000);

        // Indexes for performance
        // Most common queries: "Get payments for tenant" and "Find payment by transaction reference"
        builder.HasIndex(p => new { p.TenantId, p.PaidAt });

        builder.HasIndex(p => p.TransactionReference);

        // Foreign key to Tenant
        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Payment → SubscriptionPeriod relationship (1-to-1)
        // One payment covers exactly one period (period duration extends for multi-month via PeriodCount)
        // Principal: SubscriptionPeriod (has FK PaymentId), Dependent: Payment (has navigation Period)
        // OnDelete: SetNull - If payment is deleted, period's PaymentId becomes null (unpaid)
        builder
            .HasOne(p => p.Period)
            .WithOne(sp => sp.Payment)
            .HasForeignKey<SubscriptionPeriod>(sp => sp.PaymentId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
