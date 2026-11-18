using KuyumSmart.Domain.Invoicing;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InvoicingSettingsConfiguration : IEntityTypeConfiguration<InvoicingSettings>
{
    public void Configure(EntityTypeBuilder<InvoicingSettings> builder)
    {
        // A percentage to the hundredth, as the tenant's other percentages are.
        builder.Property(s => s.LaborSharePercent).HasPrecision(5, 2);

        builder.Property(s => s.OnlineItemName).HasMaxLength(100);

        // The seller block as columns on the row: it is always there (empty until saved), and the screens edit it.
        builder.ComplexProperty(s => s.Seller, seller => ConfigureSeller(seller));

        builder.ComplexProperty(s => s.Carrier, carrier => ConfigureCarrier(carrier));

        // The saved account as columns on the row, all of them null while none is saved.
        builder.ComplexProperty(
            s => s.PayFlexAccount,
            account =>
            {
                account.Property(a => a.Environment).HasColumnName("PayFlexEnvironment");
                account.Property(a => a.InstitutionId).HasColumnName("PayFlexInstitutionId");
                account.Property(a => a.Username).HasColumnName("PayFlexUsername").HasMaxLength(100);
                account
                    .Property(a => a.OnlineEArchivePrefix)
                    .HasColumnName("OnlineEArchivePrefix")
                    .HasMaxLength(3)
                    .IsFixedLength();
                account
                    .Property(a => a.CounterEArchivePrefix)
                    .HasColumnName("CounterEArchivePrefix")
                    .HasMaxLength(3)
                    .IsFixedLength();
                account.Property(a => a.EInvoicePrefix).HasColumnName("EInvoicePrefix").HasMaxLength(3).IsFixedLength();
                account.Property(a => a.EInvoiceSenderAlias).HasColumnName("EInvoiceSenderAlias").HasMaxLength(200);
                account.Property(a => a.EArchiveSenderAlias).HasColumnName("EArchiveSenderAlias").HasMaxLength(200);
            }
        );

        // "v1." + base64url(12 + password + 16): a 200-character password stays well inside this.
        builder.Property(s => s.PayFlexProtectedPassword).HasMaxLength(500);

        // One row per tenant.
        builder.HasIndex(s => s.TenantId).IsUnique();
    }

    /// <summary>The seller block's columns — shared with <see cref="InvoiceConfiguration"/>, which keeps it as JSON.</summary>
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
        seller.Ignore(s => s.HasWebAddress);
    }

    /// <summary>The carrier's columns — shared with <see cref="InvoiceConfiguration"/>, which keeps it as JSON.</summary>
    internal static void ConfigureCarrier(ComplexPropertyBuilder<ShippingCarrier> carrier)
    {
        carrier.Property(c => c.Title).HasMaxLength(200);
        carrier.Property(c => c.TaxNumber).HasMaxLength(11);
        carrier.Ignore(c => c.IsComplete);
    }
}
