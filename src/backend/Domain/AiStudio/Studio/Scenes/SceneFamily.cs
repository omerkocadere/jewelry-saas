namespace KuyumSmart.Domain.AiStudio.Studio.Scenes;

/// <summary>
/// One scene tile of the AI Studio catalog (playbook §5.5). A tile is a scene FAMILY: one concrete scene
/// sentence plus small pools the composer draws a different combination from on every job. Global and
/// SuperAdmin/seed-managed, not tenant-scoped. Deactivating hides the tile from new jobs only.
/// </summary>
public sealed class SceneFamily : BaseAuditableEntity<int>
{
    /// <summary>Stable, URL-safe identifier (e.g. "gift-box"). Unique; never localized.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Tile title in the picker. English DB fallback; localized via AppTranslations.</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Short description of the look. Localized like <see cref="DisplayName"/>.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Ordering of the flat tile grid (ascending). Ties break by <see cref="DisplayName"/>.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Gallery shelf for the picker's category tabs. Browsing metadata only — the composer never reads it.</summary>
    public SceneCategory Category { get; private set; }

    /// <summary>When <c>false</c>, the tile cannot be selected for new jobs; existing jobs are unaffected.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Optional S3 key of the tile cover. Only <see cref="SetThumbnail"/> writes it; every upload gets
    /// a new versioned key, so the CDN never serves a stale image.</summary>
    public string? ThumbnailKey { get; private set; }

    // ─── Content: what the composer builds the prompt from (SceneContent value) ─────────────────

    /// <summary>Completes "Replace the entire background and scene behind the [product] with …" — materials
    /// and mood in one visual sentence.</summary>
    public string SceneSentence { get; private set; } = string.Empty;

    /// <summary>Scene-specific prop stylings; the composer draws one per variation (JSON list).</summary>
    public IReadOnlyList<string> PropPool { get; private set; } = [];

    /// <summary>Scene palette clauses; the composer draws one per variation (JSON list). Colour-identity
    /// tiles (Bold Color Block) keep their colour variants here.</summary>
    public IReadOnlyList<string> PalettePool { get; private set; } = [];

    /// <summary>Scene-specific negatives for the prompt's closing guard. Universal rules (no people,
    /// identity) live in the composer.</summary>
    public string Avoid { get; private set; } = string.Empty;

    /// <summary>Optional scene-owned placements (JSON list). Empty for most tiles — jewelry-type placements
    /// apply. Tiles whose placement IS the scene (Levitation, Still Water) carry their own here,
    /// replacing the type pool.</summary>
    public IReadOnlyList<string> PlacementPool { get; private set; } = [];

    /// <summary>Channels this tile suits — picker highlight only, never a restriction (JSON list).</summary>
    public IReadOnlyList<AiStudioChannel> RecommendedChannels { get; private set; } = [];

    /// <summary>Compatible light modes in recommendation order (first = the tile's default). The composer
    /// draws one per variation; the user is never asked. At least one is required (JSON list).</summary>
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

    /// <summary>Updates every editable field except <see cref="Key"/> (immutable) and
    /// <see cref="ThumbnailKey"/> (owned by <see cref="SetThumbnail"/>).</summary>
    public void Update(
        string displayName,
        string description,
        SceneCategory category,
        int sortOrder,
        SceneContent content
    ) => Apply(displayName, description, category, sortOrder, content);

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    /// <summary>Points the tile at a new thumbnail object, or clears it (<c>null</c>).</summary>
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
        // Empty pools or a missing light mode are authoring errors — fail loudly.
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
        // May be empty: empty means jewelry-type placements apply.
        PlacementPool = [.. (content.PlacementPool ?? []).Select(p => p.Trim())];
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
