using KuyumSmart.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.Property(s => s.CancellationReason).HasMaxLength(1000);
        builder.Property(s => s.MonthlyDiscount).HasPrecision(18, 2).HasDefaultValue(0m);

        builder
            .HasOne(s => s.Plan)
            .WithMany()
            .HasForeignKey(s => s.PlanId)
            .OnDelete(DeleteBehavior.Restrict)
            // Plan navigation is required at the DB level (FK is non-nullable),
            // but we mark IsRequired(false) to silence EF's global query filter
            // warning — see docs/EF-GLOBAL-QUERY-FILTER-WARNING.md.
            .IsRequired(false);

        builder.HasIndex(s => s.PlanId);

        // One subscription per tenant. Without this, two concurrent CreateSubscription
        // calls for the same tenant can both pass the AnyAsync precheck and create
        // duplicates, after which SingleOrDefaultAsync in every other handler throws.
        builder.HasIndex(s => s.TenantId).IsUnique();
    }
}
