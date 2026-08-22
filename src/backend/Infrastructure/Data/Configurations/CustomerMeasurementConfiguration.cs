using KuyumSmart.Domain.Customers;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CustomerMeasurementConfiguration : IEntityTypeConfiguration<CustomerMeasurement>
{
    public void Configure(EntityTypeBuilder<CustomerMeasurement> builder)
    {
        builder.Property(m => m.Note).HasMaxLength(200);

        // precision(5,2), the same as Product.MeasurementValue — a ring size and the ring's size have
        // to be comparable.
        builder.Property(m => m.Value).HasPrecision(5, 2);

        // One value per kind per customer: a second "ring size" is a correction, not a new fact.
        builder.HasIndex(m => new { m.CustomerId, m.MeasurementType }).IsUnique();
    }
}
