using KuyumSmart.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.Property(s => s.CancellationReason).HasMaxLength(1000);

        builder
            .HasOne(s => s.Plan)
            .WithMany()
            .HasForeignKey(s => s.PlanId)
            .OnDelete(DeleteBehavior.Restrict)
            // Plan navigation is required at the DB level (FK is non-nullable),
            // but we mark IsRequired(false) to silence EF's global query filter
            // warning — see docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md.
            .IsRequired(false);

        builder.HasIndex(s => s.PlanId);

        // One subscription per tenant. Without this, two concurrent CreateSubscription
        // calls for the same tenant can both pass the AnyAsync precheck and create
        // duplicates, after which SingleOrDefaultAsync in every other handler throws.
        builder.HasIndex(s => s.TenantId).IsUnique();

        // Its periods carry this tenant and are held to it by the pair. The platform opens them for a tenant it names,
        // in a scope with no tenant to stamp, so a period takes it from here.
        builder.HasAlternateKey(s => new { s.TenantId, s.Id });
    }
}
