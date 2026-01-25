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
        // CRITICAL: "Zombi Abonelik Yok" - One tenant can only have ONE ACTIVE subscription
        // Partial unique index: Only enforced where EndedAt IS NULL (active subscriptions)
        // This allows multiple historical subscriptions (EndedAt != NULL) for reactivation scenarios
        builder.HasIndex(s => s.TenantId).HasFilter("[EndedAt] IS NULL").IsUnique();

        // Composite index for GetAllTenantsQuery queries
        // Supports: Include(t => t.Subscriptions.Where(s => s.EndedAt == null))
        // Covering index: Also supports (TenantId) and (TenantId, EndedAt) queries without additional indexes
        // IsDescending: TenantId ASC, EndedAt ASC, StartedAt DESC (for historical subscription ordering)
        // NOTE: OrderByDescending in query is redundant due to unique constraint (max 1 active subscription per tenant)
        builder
            .HasIndex(s => new
            {
                s.TenantId,
                s.EndedAt,
                s.StartedAt,
            })
            .IsDescending(false, false, true);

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
