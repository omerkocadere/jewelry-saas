using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TrackedOrderCallConfiguration : IEntityTypeConfiguration<TrackedOrderCall>
{
    public void Configure(EntityTypeBuilder<TrackedOrderCall> builder)
    {
        builder.ToTable("TrackedOrderCalls");
        builder.Property(c => c.Note).HasMaxLength(TrackedOrderCall.NoteMaxLength);
    }
}
