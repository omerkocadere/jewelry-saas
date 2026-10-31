using KuyumSmart.Domain.SubscriptionPeriods;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SubscriptionPeriodConfiguration : IEntityTypeConfiguration<SubscriptionPeriod>
{
    public void Configure(EntityTypeBuilder<SubscriptionPeriod> builder)
    {
        // Query by date ranges for status computation
        builder.HasIndex(sp => new { sp.SubscriptionId, sp.PeriodEnd });
        builder.HasIndex(sp => new { sp.PeriodEnd, sp.GracePeriodEnd });

        // The Subscription.Periods collection is exposed as IReadOnlyCollection over a private
        // _periods backing field; EF auto-detects the field via the _<PropertyName> convention
        // and writes through it.
        // A period carries its subscription's tenant and is held to it by the pair.
        builder
            .HasOne(sp => sp.Subscription)
            .WithMany(s => s.Periods)
            .HasForeignKey(sp => new { sp.TenantId, sp.SubscriptionId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.ClientSetNull);

        // Its payments carry this tenant and are held to it by the pair (PaymentConfiguration).
        builder.HasAlternateKey(sp => new { sp.TenantId, sp.Id });
    }
}
