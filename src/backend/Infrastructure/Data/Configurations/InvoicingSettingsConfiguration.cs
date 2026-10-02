using KuyumSmart.Domain.Invoicing;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InvoicingSettingsConfiguration : IEntityTypeConfiguration<InvoicingSettings>
{
    public void Configure(EntityTypeBuilder<InvoicingSettings> builder)
    {
        // A percentage to the hundredth, as the shop's other percentages are.
        builder.Property(s => s.LaborSharePercent).HasPrecision(5, 2);

        // The seller block as columns on the row: it is always there (empty until saved), and the screens edit it.
        builder.ComplexProperty(
            s => s.Seller,
            seller => ConfigureSeller(seller)
        );

        builder.ComplexProperty(s => s.Carrier, carrier => ConfigureCarrier(carrier));

        builder.Property(s => s.PayFlexUsername).HasMaxLength(100);

        // "v1." + base64url(12 + password + 16): a 200-character password stays well inside this.
        builder.Property(s => s.PayFlexProtectedPassword).HasMaxLength(500);

        builder.Property(s => s.EArchivePrefix).HasMaxLength(3).IsFixedLength();
        builder.Property(s => s.EInvoicePrefix).HasMaxLength(3).IsFixedLength();
        builder.Property(s => s.SenderAlias).HasMaxLength(200);

        // A computed view of the columns above, not a column of its own.
        builder.Ignore(s => s.PayFlexAccount);

        // One row per shop.
        builder.HasIndex(s => s.TenantId).IsUnique();
    }

    /// <summary>The seller block's columns — shared with <see cref="OrderInvoiceConfiguration"/>, which keeps it as JSON.</summary>
    internal static void ConfigureSeller(ComplexPropertyBuilder<SellerIdentity> seller)
    {
        seller.Property(s => s.Title).HasMaxLength(200);
        seller.Property(s => s.TaxNumber).HasMaxLength(11);
        seller.Property(s => s.TaxOffice).HasMaxLength(100);
        seller.Property(s => s.AddressLine).HasMaxLength(300);
        seller.Property(s => s.District).HasMaxLength(100);
        seller.Property(s => s.City).HasMaxLength(100);
        seller.Property(s => s.Phone).HasMaxLength(30);
        seller.Property(s => s.Email).HasMaxLength(200);
        seller.Property(s => s.WebAddress).HasMaxLength(300);
        seller.Ignore(s => s.IsComplete);
    }

    /// <summary>The carrier's columns — shared with <see cref="OrderInvoiceConfiguration"/>, which keeps it as JSON.</summary>
    internal static void ConfigureCarrier(ComplexPropertyBuilder<ShippingCarrier> carrier)
    {
        carrier.Property(c => c.Title).HasMaxLength(200);
        carrier.Property(c => c.TaxNumber).HasMaxLength(11);
        carrier.Ignore(c => c.IsComplete);
    }
}
