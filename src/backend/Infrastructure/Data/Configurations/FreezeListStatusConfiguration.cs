using KuyumSmart.Domain.Compliance;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListStatusConfiguration : IEntityTypeConfiguration<FreezeListStatus>
{
    public void Configure(EntityTypeBuilder<FreezeListStatus> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.LastError).HasMaxLength(1000);
        builder
            .HasOne<FreezeListVersion>()
            .WithMany()
            .HasForeignKey(s => s.LastRescannedVersionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasData(new FreezeListStatus { Id = FreezeListStatus.SingletonId });
    }
}
