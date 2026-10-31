using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class WhatsAppCustomerConfiguration : IEntityTypeConfiguration<WhatsAppCustomer>
{
    public void Configure(EntityTypeBuilder<WhatsAppCustomer> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(TrackedOrder.NameMaxLength);
        builder.Property(c => c.Phone).HasMaxLength(TrackedOrder.PhoneMaxLength);
        builder.Property(c => c.City).HasMaxLength(TrackedOrder.PlaceMaxLength);
        builder.Property(c => c.District).HasMaxLength(TrackedOrder.PlaceMaxLength);
        builder.Property(c => c.AddressLine).HasMaxLength(TrackedOrder.AddressMaxLength);
        builder.Property(c => c.Key).HasMaxLength(TrackedOrder.CustomerKeyMaxLength);
        builder.Property(c => c.Note).HasMaxLength(WhatsAppCustomer.NoteMaxLength);
        // Folded before they are stored, and the term the same way (OrderSearchText): compared exactly, as an order's.
        builder
            .Property(c => c.SearchKey)
            .HasMaxLength(TrackedOrder.CustomerSearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder
            .Property(c => c.PhoneSearchKey)
            .HasMaxLength(TrackedOrder.PhoneSearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");

        // One record per person in a tenant: two saves making the same new customer at once, the second is refused
        // here.
        builder.HasIndex(c => new { c.TenantId, c.Key }).IsUnique();

        // Their orders carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(c => new { c.TenantId, c.Id });

        // A customer is never recorded without a number: every form refuses one, and the table holds the line.
        builder.ToTable(table => table.HasCheckConstraint("CK_WhatsAppCustomers_Phone", "[Phone] <> N''"));
    }
}
