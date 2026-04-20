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
        // AllowPublicProducts (master switch for public access)
        // No HasDefaultValue — C# initializer (= true) handles the default.
        // HasDefaultValue(true) on bool uses CLR default (false) as sentinel,
        // making it impossible to INSERT AllowPublicProducts = false.
        builder.Property(s => s.AllowPublicProducts).IsRequired();

        // PreferredCurrency (None=0, TRY=1, USD=2, EUR=3)
        builder
            .Property(s => s.PreferredCurrency)
            .IsRequired()
            .HasDefaultValue(DisplayCurrency.TRY)
            .HasSentinel(DisplayCurrency.None);

        // Label defaults (nullable enum → int? in DB)
        builder.Property(s => s.DefaultLabelType).HasConversion<int?>();
        builder.Property(s => s.DefaultLabelSheetSize).HasConversion<int?>();

        // One-to-one with Tenant (unique FK constraint)
        builder.HasIndex(s => s.TenantId).IsUnique();
    }
}
