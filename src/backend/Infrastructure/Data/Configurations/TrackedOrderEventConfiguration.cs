using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TrackedOrderEventConfiguration : IEntityTypeConfiguration<TrackedOrderEvent>
{
    public void Configure(EntityTypeBuilder<TrackedOrderEvent> builder)
    {
        builder.ToTable("TrackedOrderEvents");
        builder.Property(e => e.Detail).HasMaxLength(TrackedOrderEvent.DetailMaxLength);
    }
}
