namespace KuyumSmart.Domain.AiStudio.Studio.Scenes;

/// <summary>
/// One scene tile of the AI Studio catalog (playbook §5.5 / §5.6). A tile is not a single frozen scene but a
/// scene FAMILY: a concrete scene sentence plus small per-scene pools (props, palettes) the composer draws
/// different combinations from on every job — that draw variety is what keeps a tenant's feed from going
/// monotone. Global and SuperAdmin/seed-managed — not tenant-scoped, like <c>CreditPackage</c>. A render job
/// binds to exactly one scene family; the light-mood axis (<see cref="LightMode"/>) is drawn per variation by
/// the composer from the tile's <see cref="CompatibleLightModes"/>, never picked by the user (catalog v2). The
/// composer expands both scene and light into the actual per-variation prompts. Soft-deactivate via <see cref="IsActive"/>:
/// existing jobs keep their reference, but the tile disappears from the picker for new jobs.
/// </summary>
public sealed class SceneFamily : BaseAuditableEntity<int>
{
    /// <summary>Stable, URL-safe identifier (e.g. "gift-box"). Unique; never localized.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Tile title in the picker. DB fallback; localized via AppTranslations
    /// (<c>AiStudio.Scene.{Key}.DisplayName</c>) at query time.</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Short marketing description of the look. DB fallback; localized like <see cref="DisplayName"/>.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Ordering of the flat tile grid (ascending). Ties break by <see cref="DisplayName"/>.</summary>
    public int SortOrder { get; private set; }

    /// <summary>The gallery shelf this tile sits on — the picker's category-tab filter axis. Browsing metadata
    /// only; the composer never reads it (see <see cref="SceneCategory"/>).</summary>
    public SceneCategory Category { get; private set; }

    /// <summary>When <c>false</c>, the tile cannot be selected for new jobs; existing jobs are unaffected.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Optional S3 key of the tile thumbnail. Owned exclusively by the thumbnail upload/remove flow
    /// (<see cref="SetThumbnail"/>) — never part of content updates, so clients never handle raw S3 keys.
    /// Keys are versioned per upload, which keeps CDN caches from ever serving a stale image.</summary>
    public string? ThumbnailKey { get; private set; }

    // ─── Content: what the composer builds the prompt from (SceneContent value) ─────────────────

    /// <summary>The concrete scene sentence — completes "Replace the entire background and scene behind the
    /// [product] with …". Describes materials and mood in one visual clause (Google: describe the scene,
    /// don't list words), e.g. "an opened premium jewelry gift box on a softly styled tabletop".</summary>
    public string SceneSentence { get; private set; } = string.Empty;

    /// <summary>Scene-specific prop stylings the composer draws from per variation (JSON list). Concrete and
    /// visible ("a single white flower beside the box"), never invisible adjectives; ≤3 props per JCK.</summary>
    public IReadOnlyList<string> PropPool { get; private set; } = [];

    /// <summary>Scene-appropriate palette clauses the composer draws from per variation (JSON list). For tiles
    /// whose identity IS a colour (Bold Color Block), this pool carries the colour variants.</summary>
    public IReadOnlyList<string> PalettePool { get; private set; } = [];

    /// <summary>Scene-specific negatives folded into the prompt's closing guard. Universal rules (no people,
    /// identity preservation) live in the composer's shared guardrails, not here.</summary>
    public string Avoid { get; private set; } = string.Empty;

    /// <summary>Channels this tile suits — picker highlight only, never a restriction (JSON list).</summary>
    public IReadOnlyList<AiStudioChannel> RecommendedChannels { get; private set; } = [];

    /// <summary>Light modes that suit this scene, in recommendation order (first = the tile's natural default —
    /// e.g. Levitation leads with HardShadow). The composer draws one per variation (catalog v2 — never asked of
    /// the user); a scene must declare at least one, enforced in <see cref="Apply"/> (JSON list).</summary>
    public IReadOnlyList<LightMode> CompatibleLightModes { get; private set; } = [];

    private SceneFamily() { }

    public static SceneFamily Create(
        string key,
        string displayName,
        string description,
        SceneCategory category,
        int sortOrder,
        SceneContent content
    )
    {
        var scene = new SceneFamily { Key = NormalizeKey(key) };
        scene.Apply(displayName, description, category, sortOrder, content);
        return scene;
    }

    /// <summary>Updates every editable field except <see cref="Key"/> (immutable identifier) and
    /// <see cref="ThumbnailKey"/> (owned by the thumbnail flow via <see cref="SetThumbnail"/>).</summary>
    public void Update(
        string displayName,
        string description,
        SceneCategory category,
        int sortOrder,
        SceneContent content
    ) => Apply(displayName, description, category, sortOrder, content);

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    /// <summary>Points the tile at a freshly stored thumbnail object, or clears it (<c>null</c>).</summary>
    public void SetThumbnail(string? key) => ThumbnailKey = string.IsNullOrWhiteSpace(key) ? null : key.Trim();

    private void Apply(
        string displayName,
        string description,
        SceneCategory category,
        int sortOrder,
        SceneContent content
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(content.SceneSentence);
        ArgumentException.ThrowIfNullOrWhiteSpace(content.Avoid);
        ArgumentOutOfRangeException.ThrowIfNegative(sortOrder);
        if (!Enum.IsDefined(category))
            throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown scene category.");
        // A family without pools would collapse Explore mode into identical draws; a scene without any
        // compatible light mode could never be rendered at all. Both are authoring errors — fail loudly.
        ArgumentOutOfRangeException.ThrowIfZero(content.PropPool.Count);
        ArgumentOutOfRangeException.ThrowIfZero(content.PalettePool.Count);
        ArgumentOutOfRangeException.ThrowIfZero(content.CompatibleLightModes.Count);
        if (content.CompatibleLightModes.Any(mode => !Enum.IsDefined(mode)))
            throw new ArgumentOutOfRangeException(
                nameof(content),
                content,
                "Unknown light mode in CompatibleLightModes."
            );

        DisplayName = displayName.Trim();
        Description = description.Trim();
        Category = category;
        SortOrder = sortOrder;
        SceneSentence = content.SceneSentence.Trim();
        PropPool = [.. content.PropPool.Select(p => p.Trim())];
        PalettePool = [.. content.PalettePool.Select(p => p.Trim())];
        Avoid = content.Avoid.Trim();
        RecommendedChannels = content.RecommendedChannels;
        CompatibleLightModes = [.. content.CompatibleLightModes.Distinct()];
    }

    private static string NormalizeKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key.Trim().ToLowerInvariant();
    }
}
