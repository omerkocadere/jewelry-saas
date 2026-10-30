using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TrackedOrderLineChoiceConfiguration : IEntityTypeConfiguration<TrackedOrderLineChoice>
{
    public void Configure(EntityTypeBuilder<TrackedOrderLineChoice> builder)
    {
        builder.ToTable("TrackedOrderLineChoices");

        // The web shop's option name, matched exactly as the tenant's mappings hold it (VariantFieldMapping).
        builder
            .Property(c => c.Option)
            .HasMaxLength(TrackedOrderLine.AttributeMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        // The database's own collation: a filter for "KALP" finds "Kalp".
        builder.Property(c => c.Value).HasMaxLength(TrackedOrderLine.AttributeMaxLength).IsRequired();

        // The list's chain, size and figure filters start here: a seek on the column and the value, the tenant checked
        // inside the index, and the piece read from it with no key lookup.
        builder
            .HasIndex(c => new
            {
                c.Field,
                c.Value,
                c.TenantId,
            })
            .IncludeProperties(c => c.TrackedOrderLineId)
            .HasDatabaseName("IX_TrackedOrderLineChoices_Field_Value_TenantId");
    }
}
