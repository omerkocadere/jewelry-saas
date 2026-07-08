namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// One generated variation belonging to an <see cref="AiStudioJob"/>. Each asset is a stored WebP in S3
/// and a tenant-scoped library item. Assets can be exported in several sizes or linked into a product's
/// image gallery (see the AI Studio library endpoints). Soft-deletable (<see cref="FullAuditableEntity{T}"/>):
/// these are PAID images — a delete must be recoverable, and usage analytics must keep counting deleted rows
/// (a hard delete would erase exactly the "disliked" evidence and bias every like-rate upward).
/// </summary>
public sealed class AiStudioAsset : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int JobId { get; set; }

    /// <summary>Full S3 object key of the stored variation (e.g. <c>ai-studio/5/123/2.webp</c>).</summary>
    public string AssetKey { get; set; } = string.Empty;

    /// <summary>1-based ordinal of this variation within its job (1..N). Surfaced verbatim to the user
    /// ("Variation 1, 2, …") and embedded in the variation's S3 key and download filename.</summary>
    public int VariationNumber { get; set; }

    // --- Provenance / "which model made this image" metadata (one row per generated variation) ---
    // With the variety engine each variation has its OWN prompt and seed, so these live on the asset,
    // not the job. They power audit, "reproduce/iterate", favorites and the recipe-reuse reference.

    /// <summary>The provider model id that rendered this variation (e.g. <c>fal-ai/nano-banana-2/edit</c>).
    /// Empty for legacy/stub rows. Recorded from the per-tier model resolved at render time.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>Random seed used for this exact variation. Internal/technical only — never shown to the
    /// jeweler; kept so a result can be reproduced within the same model + prompt + input.</summary>
    public long Seed { get; set; }

    /// <summary>The full positive prompt the variety engine composed for THIS variation (the "recipe").
    /// Re-used verbatim when this asset is picked as a style reference ("generate in this style").</summary>
    public string ComposedPrompt { get; set; } = string.Empty;

    /// <summary>The structured recipe the composer produced for THIS variation — scene key, placement, lighting,
    /// palette, props and the jeweler's free-text direction — as a small JSON blob (see <c>RenderRecipe</c>).
    /// Empty until the composer fills it. Channel and role are NOT duplicated here — they live in their own
    /// columns. Re-applied — not the flat prompt — when this asset is chosen as a style reference ("generate in
    /// this style"), so the full look (including the user direction) transfers onto a different product while
    /// the new job keeps channel/role control.</summary>
    public string RecipeJson { get; set; } = string.Empty;

    /// <summary>Snapshot of the scene Key this variation was rendered with (the tile may be renamed/deactivated
    /// later; the snapshot keeps the library row self-describing).</summary>
    public string SceneKeySnapshot { get; set; } = string.Empty;

    /// <summary>Channel this variation was produced for (drives its aspect ratio / tier).</summary>
    public AiStudioChannel Channel { get; set; }

    /// <summary>Quality tier used (implied by <see cref="Channel"/>); recorded for audit/cost analysis.</summary>
    public AiImageTier Tier { get; set; }

    /// <summary>The composition role this variation was rendered as (Main / Detail / Scale / Styled) — recorded
    /// for audit/display ("what job does this image do"). Structural metadata only: deliberately NOT part of
    /// <see cref="RecipeJson"/> — reproduction re-varies the role per the new job rather than pinning it.</summary>
    public CompositionRole Role { get; set; }

    /// <summary>Snapshot of the owning job's jewelry type at render time — copied here for the same reason as
    /// <see cref="SceneKeySnapshot"/>/<see cref="Channel"/>/<see cref="Tier"/>/<see cref="Role"/>: analytics and
    /// audit consumers read the asset's own row instead of joining back to <c>AiStudioJob</c>.</summary>
    public JewelryType JewelryType { get; set; }

    /// <summary>When this variation re-used another asset's recipe ("generate in the style of that image"),
    /// the source asset id. Null for normal generations.</summary>
    public int? SourceRecipeAssetId { get; set; }

    /// <summary>Jeweler-toggled favorite flag; powers the library "favorites only" filter.</summary>
    public bool IsFavorite { get; set; }

    public AiStudioJob? Job { get; set; }
}
