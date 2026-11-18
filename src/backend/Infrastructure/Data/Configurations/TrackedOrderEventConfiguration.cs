using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TrackedOrderEventConfiguration : IEntityTypeConfiguration<TrackedOrderEvent>
{
    public void Configure(EntityTypeBuilder<TrackedOrderEvent> builder)
    {
        builder.ToTable("TrackedOrderEvents");
        builder.Property(e => e.Detail).HasMaxLength(TrackedOrderEvent.DetailMaxLength);

        // Each order's timeline in the order it was taken: the list's "Son işlem" is the last step of each page order's
        // (TrackedOrderReadModel), one seek that holds what the row shows, and the detail reads the whole of one. It is
        // the index of the key to the order too, in place of one of its own, so a step's save writes no more than it did.
        builder
            .HasIndex(e => new
            {
                e.TenantId,
                e.TrackedOrderId,
                e.At,
                e.Id,
            })
            .IncludeProperties(e => new { e.Kind, e.CreatedBy });
    }
}
