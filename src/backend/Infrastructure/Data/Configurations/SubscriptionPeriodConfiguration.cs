using KuyumSmart.Domain.SubscriptionPeriods;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SubscriptionPeriodConfiguration : IEntityTypeConfiguration<SubscriptionPeriod>
{
    public void Configure(EntityTypeBuilder<SubscriptionPeriod> builder)
    {
        builder.Property(sp => sp.Amount).HasPrecision(18, 2);
        builder.Property(sp => sp.EffectivePricePerSeatSnapshot).HasPrecision(18, 2);
        builder.Property(sp => sp.MonthlyDiscountSnapshot).HasPrecision(18, 2).HasDefaultValue(0m);
        // Query by date ranges for status computation
        builder.HasIndex(sp => new { sp.SubscriptionId, sp.PeriodEnd });
        builder.HasIndex(sp => new { sp.PeriodEnd, sp.GracePeriodEnd });

        // The Subscription.Periods collection is exposed as IReadOnlyCollection over a private
        // _periods backing field; EF auto-detects the field via the _<PropertyName> convention
        // and writes through it.
        // See ProductImageConfiguration for the rationale behind IsRequired(false).
        builder.HasOne(sp => sp.Subscription).WithMany(s => s.Periods).IsRequired(false);

        // NOTE: Payment relationship is configured from PaymentConfiguration (one-to-many)
    }
}
