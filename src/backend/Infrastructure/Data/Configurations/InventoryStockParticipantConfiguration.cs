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

        builder
            .HasOne(p => p.InventoryStock)
            .WithMany(s => s.Participants)
            .HasForeignKey(p => p.InventoryStockId)
            .IsRequired(false)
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
