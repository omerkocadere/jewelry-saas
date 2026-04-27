using KuyumSmart.Domain.SubscriptionPeriods;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SubscriptionPeriodConfiguration : IEntityTypeConfiguration<SubscriptionPeriod>
{
    public void Configure(EntityTypeBuilder<SubscriptionPeriod> builder)
    {
        builder.Property(sp => sp.Amount).HasPrecision(18, 2);

        // Query by date ranges for status computation
        builder.HasIndex(sp => new { sp.SubscriptionId, sp.PeriodEnd });
        builder.HasIndex(sp => new { sp.PeriodEnd, sp.GracePeriodEnd });

        // The Subscription.Periods collection uses the _periods backing field, auto-detected by
        // EF Core via the field-name convention (_<PropertyName>).
        // See ProductImageConfiguration for the rationale behind IsRequired(false).
        builder.HasOne(sp => sp.Subscription).WithMany("Periods").IsRequired(false);

        // NOTE: Payment relationship is configured from PaymentConfiguration (one-to-many)
    }
}
