using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListScreeningConfiguration : IEntityTypeConfiguration<FreezeListScreening>
{
    public void Configure(EntityTypeBuilder<FreezeListScreening> builder)
    {
        builder
            .HasOne<Counterparty>()
            .WithMany()
            .HasForeignKey(s => s.CounterpartyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<FreezeListVersion>()
            .WithMany()
            .HasForeignKey(s => s.VersionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new
        {
            s.TenantId,
            s.CounterpartyId,
            s.ScreenedAt,
        });
    }
}
