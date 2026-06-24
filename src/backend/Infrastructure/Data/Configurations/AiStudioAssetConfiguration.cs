using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class AiStudioAssetConfiguration : IEntityTypeConfiguration<AiStudioAsset>
{
    public void Configure(EntityTypeBuilder<AiStudioAsset> builder)
    {
        builder.Property(a => a.AssetKey).HasMaxLength(512).IsRequired();

        // No HasIndex(JobId): EF Core auto-indexes the FK column by convention.

        // The library list (GetAiStudioLibraryQuery) is the primary user-facing query: paged, newest-first
        // within a tenant (WHERE TenantId = x ORDER BY Created DESC). The auto {TenantId} index alone forces
        // a sort of every tenant row; this composite gives index-ordered Top-N pagination, mirroring the
        // {TenantId, Created} / {TenantId, PaidAt} indexes on CreditTransaction and Payment.
        builder.HasIndex(a => new { a.TenantId, a.Created });
    }
}
