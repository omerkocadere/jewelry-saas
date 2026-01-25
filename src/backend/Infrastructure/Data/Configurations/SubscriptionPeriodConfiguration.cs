using KuyumSmart.Domain.SubscriptionPeriods;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for SubscriptionPeriod entity.
/// Configures billing period structure, payment relationships, and indexes.
/// </summary>
public sealed class SubscriptionPeriodConfiguration : IEntityTypeConfiguration<SubscriptionPeriod>
{
    public void Configure(EntityTypeBuilder<SubscriptionPeriod> builder)
    {
        builder.Property(sp => sp.SubscriptionId).IsRequired();
        builder.Property(sp => sp.PeriodStart).IsRequired();
        builder.Property(sp => sp.PeriodEnd).IsRequired();
        builder.Property(sp => sp.GracePeriodEnd).IsRequired();
        builder.Property(sp => sp.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(sp => sp.PlanSnapshot).HasConversion<int>().IsRequired();
        builder.Property(sp => sp.IsTrial).IsRequired().HasDefaultValue(false);
        builder.Property(sp => sp.PaymentId);

        // Indexes for performance
        // Most common query: "Get current unpaid period for subscription"
        builder.HasIndex(sp => new
        {
            sp.SubscriptionId,
            sp.PaymentId,
            sp.PeriodEnd,
        });

        // Query by date ranges for status computation
        builder.HasIndex(sp => new { sp.PeriodEnd, sp.GracePeriodEnd });

        // NOTE: Subscription relationship is configured from SubscriptionConfiguration (one-to-many)
        // NOTE: Payment relationship is configured from PaymentConfiguration (one-to-one)
    }
}
