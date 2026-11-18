using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class AiStudioAssetConfiguration : IEntityTypeConfiguration<AiStudioAsset>
{
    public void Configure(EntityTypeBuilder<AiStudioAsset> builder)
    {
        builder.Property(a => a.AssetKey).HasMaxLength(512).IsRequired();

        // Provenance metadata column lengths. ComposedPrompt mirrors the job's old 2000 cap; ModelId holds a
        // fal model id; CreativeDirectionKey holds a direction Key (stable, not an FK — see
        // AiStudioAsset.CreativeDirectionKey). SourceRecipeAssetId is a deliberate plain scalar (no
        // navigation/FK) — a self-referential FK would add a cascade path for no behavioral gain here.
        builder.Property(a => a.ModelId).HasMaxLength(128);
        builder.Property(a => a.ComposedPrompt).HasMaxLength(2000);
        // The identity layer is short and code-owned (design lock + colour lock + end guard, ~600 chars today),
        // but it shares ComposedPrompt's cap so a future rule can be added without a second migration.
        builder.Property(a => a.SystemPrompt).HasMaxLength(2000);
        builder.Property(a => a.CreativeDirectionKey).HasMaxLength(64).IsRequired();

        // RecipeJson is a small JSON blob (no fixed cap) → leave it nvarchar(max) by convention; the composer
        // (Dilim 2) bounds the content. Channel/Tier/SourceRecipeAssetId/Seed/IsFavorite map by EF
        // convention (enum→int, int?→nullable int, bool→bit) — no explicit configuration needed.

        // No HasIndex on the job: EF Core indexes the key to it, (TenantId, JobId), by convention.

        // The library list (GetAiStudioLibraryQuery) is the primary user-facing query: paged, newest-first
        // within a tenant (WHERE TenantId = x ORDER BY Created DESC). The auto {TenantId} index alone forces
        // a sort of every tenant row; this composite gives index-ordered Top-N pagination, mirroring the
        // {TenantId, Created} / {TenantId, PaidAt} indexes on CreditTransaction and Payment.
        builder.HasIndex(a => new { a.TenantId, a.Created });

        // The library's count seeks this: alone for the platform, intersected with {TenantId, Created} for a tenant.
        // 2 and 6 logical reads on KuyumSmartTest, 332 for the table without it (#239).
        builder.HasIndex(a => a.IsDeleted);
    }
}
