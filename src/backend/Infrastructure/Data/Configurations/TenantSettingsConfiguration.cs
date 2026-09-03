using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Vaults;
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

        // Tenant-custom ZPL template — unbounded length, stored as nvarchar(max).
        builder.Property(s => s.LabelZplTemplate).HasColumnType("nvarchar(max)");

        // Without a default, every row already in the table gets 0 — which is not a member of the enum
        // at all, so the shop's transfer rule would be decided by whatever a switch falls through to.
        // HasSentinel is required alongside it, or EF warns and the CLR default becomes unsettable.
        builder
            .Property(s => s.VaultTransferApprovalMode)
            .HasDefaultValue(VaultTransferApprovalMode.RequirePermission)
            .HasSentinel(VaultTransferApprovalMode.RequirePermission);

        // A percentage between 0 and 100, to the kuruş of a percent. No default: zero is the CLR
        // default and is also the intended one — the shop's price is the price until it says otherwise
        // — so an existing row landing on 0 lands on the right answer rather than on a fall-through.
        builder.Property(s => s.SellerLatitudePercent).HasPrecision(5, 2);

        // One-to-one with Tenant (unique FK constraint)
        builder.HasIndex(s => s.TenantId).IsUnique();
    }
}
