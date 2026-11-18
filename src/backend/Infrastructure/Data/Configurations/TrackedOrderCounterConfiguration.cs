using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TrackedOrderCounterConfiguration : IEntityTypeConfiguration<TrackedOrderCounter>
{
    public void Configure(EntityTypeBuilder<TrackedOrderCounter> builder)
    {
        // One row per tenant, keyed by the tenant: a single int key is an identity column by convention, and this one
        // is the tenant's id, written by the MERGE that bumps it.
        builder.HasKey(c => c.TenantId);
        builder.Property(c => c.TenantId).ValueGeneratedNever();
    }
}
