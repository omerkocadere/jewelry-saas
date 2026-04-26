using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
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
        // C# initializer (= true) handles the default.

        // PreferredCurrency (None=0, TRY=1, USD=2, EUR=3)
        // HasSentinel(None) required because CLR default (None) differs from SQL default (TRY).
        builder
            .Property(s => s.PreferredCurrency)
            .HasDefaultValue(DisplayCurrency.TRY)
            .HasSentinel(DisplayCurrency.None);

        // Tenant-custom ZPL template — unbounded length, stored as nvarchar(max).
        builder.Property(s => s.LabelZplTemplate).HasColumnType("nvarchar(max)");

        // One-to-one with Tenant (unique FK constraint)
        builder.HasIndex(s => s.TenantId).IsUnique();
    }
}
