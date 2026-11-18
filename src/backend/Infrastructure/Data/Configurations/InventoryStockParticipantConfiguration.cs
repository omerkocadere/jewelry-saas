using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class InventoryStockParticipantConfiguration : IEntityTypeConfiguration<InventoryStockParticipant>
{
    public void Configure(EntityTypeBuilder<InventoryStockParticipant> builder)
    {
        builder.HasKey(p => new { p.InventoryStockId, p.UserId });

        builder.Property(p => p.JoinedAt).IsRequired();
        builder.Property(p => p.ScansCount).HasDefaultValue(0);

        // A counter carries the count's tenant and is held to it by the pair.
        builder
            .HasOne(p => p.InventoryStock)
            .WithMany(s => s.Participants)
            .HasForeignKey(p => new { p.TenantId, p.InventoryStockId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasOne(typeof(ApplicationUser), nameof(InventoryStockParticipant.User))
            .WithMany()
            .HasForeignKey(nameof(InventoryStockParticipant.UserId))
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.UserId);
    }
}
