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

        // NOTE: Subscription relationship is configured from SubscriptionConfiguration (one-to-many)
        // NOTE: Payment relationship is configured from PaymentConfiguration (one-to-many)
    }
}
