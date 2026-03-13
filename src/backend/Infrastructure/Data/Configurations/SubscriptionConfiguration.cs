using KuyumSmart.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for Subscription entity.
/// Configures table structure, relationships, and indexes.
/// </summary>
public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        // Required properties
        builder.Property(s => s.TenantId).IsRequired();
        builder.Property(s => s.Plan).HasConversion<int>().IsRequired();
        builder.Property(s => s.BillingCycle).HasConversion<int>().IsRequired();
        builder.Property(s => s.StartedAt).IsRequired();

        // Optional properties for cancellation tracking
        builder.Property(s => s.CancelAtPeriodEnd).IsRequired().HasDefaultValue(false);
        builder.Property(s => s.CancellationReason).HasMaxLength(1000);

        // Indexes for performance and uniqueness
        // One subscription per tenant, enforced by a simple unique index on TenantId.
        builder.HasIndex(s => s.TenantId).IsUnique();

        // Subscription → SubscriptionPeriod relationship (1-to-many)
        // A subscription has multiple billing periods
        // Cascade: Delete - When subscription is deleted, all periods are deleted
        builder
            .HasMany(s => s.Periods)
            .WithOne(sp => sp.Subscription)
            .HasForeignKey(sp => sp.SubscriptionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
