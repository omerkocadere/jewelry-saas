using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for <see cref="TenantSettings"/> — one-to-one with <see cref="Tenant"/>.
/// </summary>
public sealed class TenantSettingsConfiguration : IEntityTypeConfiguration<TenantSettings>
{
    public void Configure(EntityTypeBuilder<TenantSettings> builder)
    {
        // AllowPublicProducts — DO NOT add HasDefaultValue(true).
        // HasDefaultValue(true) on bool uses CLR default (false) as sentinel,
        // making it impossible to INSERT AllowPublicProducts = false.
        // C# initializer (= true) handles the default. The same goes for ComplianceEnabled; its migration sets the
        // column default to true by hand, so every existing tenant stays on.

        // Tenant-custom ZPL template — unbounded length, stored as nvarchar(max).
        builder.Property(s => s.LabelZplTemplate).HasColumnType("nvarchar(max)");

        // A percentage between 0 and 100, to the kuruş of a percent. No default: zero is the CLR
        // default and is also the intended one — the tenant's price is the price until it says otherwise
        // — so an existing row landing on 0 lands on the right answer rather than on a fall-through.
        builder.Property(s => s.SellerLatitudePercent).HasPrecision(5, 2);

        // One-to-one with Tenant (unique FK constraint)
        builder.HasIndex(s => s.TenantId).IsUnique();
    }
}
