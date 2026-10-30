using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class AiStudioInspirationConfiguration : IEntityTypeConfiguration<AiStudioInspiration>
{
    public void Configure(EntityTypeBuilder<AiStudioInspiration> builder)
    {
        builder.Property(i => i.AssetKey).HasMaxLength(512).IsRequired();

        // Nullable, unlike AssetKey: rows promoted before this column existed have no before-image, and neither
        // does a row whose source job carried no source key. A tile without a thumbnail is a complete tile.
        builder.Property(i => i.SourceAssetKey).HasMaxLength(512);

        // Mirrors AiStudioAssetConfiguration's caps — these columns hold copies of exactly those values.
        builder.Property(i => i.CreativeDirectionKey).HasMaxLength(64).IsRequired();
        builder.Property(i => i.ComposedPrompt).HasMaxLength(2000);
        builder.Property(i => i.ModelId).HasMaxLength(128);

        // Both nullable: a curated image needs no caption to be worth showing.
        builder.Property(i => i.Title).HasMaxLength(128);
        builder.Property(i => i.Note).HasMaxLength(512);

        // RecipeJson stays nvarchar(max) by convention (same as AiStudioAsset.RecipeJson) — the composer bounds
        // the content. Channel/Tier/JewelryType/Seed/UseCount/IsActive map by EF convention.
        //
        // SourceTenantId and SourceAssetId are deliberately plain scalars with NO foreign key. An FK on
        // SourceTenantId would make deleting a tenant either cascade the platform gallery away or block the
        // delete outright; an FK on SourceAssetId would tie a platform row's lifetime to a tenant's soft-deletable
        // (and one day purgeable) asset. Surviving both is the entire point of copying the image.

        // The gallery's ONE hot query: WHERE IsActive [AND CreativeDirectionKey = @k] ORDER BY UseCount DESC.
        // The unfiltered default sort cannot seek past CreativeDirectionKey, so it strictly wants a second
        // {IsActive, UseCount DESC} index — deliberately NOT added. A hand-curated platform gallery is tens to
        // low hundreds of rows for its whole life, and at that cardinality the optimizer picks a scan + sort over
        // a nonclustered seek with lookups anyway, so the second index would be pure write cost for a plan nothing
        // chooses. Add it if this table ever passes ~10k rows.
        //
        // SortOrder gets no index of its own for exactly the same reason, and it is the same judgement call twice
        // rather than one inherited from the other: it now leads the curation list and the gallery's "newest"
        // view, and the reorder writes scan a contiguous range of it. All three are scans over a few hundred rows.
        builder
            .HasIndex(i => new
            {
                i.IsActive,
                i.CreativeDirectionKey,
                i.UseCount,
            })
            .IsDescending(false, false, true);

        // The gallery's count (UpdateAiStudioInspirationCommand) seeks this: 2 logical reads on KuyumSmartTest, 45 for
        // the table without it (#239).
        builder.HasIndex(i => i.IsDeleted);

        // One inspiration per source asset. Makes "promote twice" a database guarantee rather than a check the
        // handler can lose a race to. Filtered so purged-source rows (SourceAssetId null) and DELETED rows don't
        // consume the slot — a curator who removed an inspiration can promote that asset again.
        //
        // De-listing is NOT deletion and deliberately keeps the slot: the row still exists, still resolves for
        // the jobs that used it, and the way back is to publish it again (SetActive) — not to promote a second
        // copy of the same image.
        builder
            .HasIndex(i => i.SourceAssetId)
            .IsUnique()
            .HasFilter("[SourceAssetId] IS NOT NULL AND [IsDeleted] = 0");
    }
}
