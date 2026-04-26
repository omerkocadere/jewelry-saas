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

        // IsRequired(false): Subscription has a global TenantFilter query filter.
        // When Subscription is filtered out (e.g., different tenant in SuperAdmin context),
        // the optional relationship allows SubscriptionPeriod.Subscription to be null
        // instead of triggering an EF Core "required end filtered out" model warning.
        // NRT (Nullable=enable) keeps the FK column NOT NULL in the schema — only the
        // EF Core model "required" flag changes, suppressing the startup warning.
        // NOTE: WithMany uses the backing-field collection; EF Core resolves _periods via
        // the Periods property name convention (fields named _<PropertyName> are auto-discovered).
        builder
            .HasOne(sp => sp.Subscription)
            .WithMany(s => s.Periods)
            .HasForeignKey(sp => sp.SubscriptionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);

        // NOTE: Payment relationship is configured from PaymentConfiguration (one-to-many)
    }
}
