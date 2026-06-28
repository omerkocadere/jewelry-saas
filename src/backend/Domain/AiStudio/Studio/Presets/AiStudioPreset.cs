namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// A render style template (catalog entity). Global and SuperAdmin/seed-managed — not tenant-scoped, just
/// like <c>CreditPackage</c> and <c>SubscriptionPlan</c>. A render job binds to exactly one preset; the preset
/// gives only the <b>main aesthetic direction</b> (<see cref="PresetStyle"/>) — the scene composer expands that
/// into the actual per-variation prompts (variety, jewelry intelligence, guardrails). Soft-deactivate via
/// <see cref="IsActive"/>: existing jobs keep their reference, but the preset can no longer be selected for new jobs.
/// </summary>
public sealed class AiStudioPreset : BaseAuditableEntity<int>
{
    /// <summary>Stable, URL-safe identifier (e.g. "luxe-black-mirror"). Unique; never localized.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>User-facing name shown in the picker. DB fallback; localized via AppTranslations
    /// (<c>AiStudio.Preset.{Key}.DisplayName</c>) at query time.</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Short marketing description of the look. DB fallback; localized like <see cref="DisplayName"/>.</summary>
    public string Description { get; private set; } = string.Empty;

    public PresetGroup Group { get; private set; }

    /// <summary>Ordering within a group (ascending). Ties break by <see cref="DisplayName"/>.</summary>
    public int SortOrder { get; private set; }

    /// <summary>When <c>false</c>, the preset cannot be selected for new jobs; existing jobs are unaffected.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Optional S3 key of a sample/illustration thumbnail for the picker.</summary>
    public string? ThumbnailKey { get; private set; }

    // ─── Style: the lean aesthetic direction the composer expands (flat columns) ──────────────
    public string Surface { get; private set; } = string.Empty;
    public string Lighting { get; private set; } = string.Empty;
    public string Mood { get; private set; } = string.Empty;
    public string Avoid { get; private set; } = string.Empty;

    /// <summary>Channels this preset suits — gallery highlight + one-click auto-mix. Stored as a JSON list
    /// (EF primitive collection).</summary>
    public IReadOnlyList<AiStudioChannel> RecommendedChannels { get; private set; } = [];

    private AiStudioPreset() { }

    public static AiStudioPreset Create(
        string key,
        string displayName,
        string description,
        PresetGroup group,
        int sortOrder,
        PresetStyle style,
        string? thumbnailKey = null
    )
    {
        var preset = new AiStudioPreset { Key = NormalizeKey(key) };
        preset.Apply(displayName, description, group, sortOrder, style, thumbnailKey);
        return preset;
    }

    /// <summary>Updates every editable field except <see cref="Key"/> (the stable identifier is immutable).</summary>
    public void Update(
        string displayName,
        string description,
        PresetGroup group,
        int sortOrder,
        PresetStyle style,
        string? thumbnailKey
    ) => Apply(displayName, description, group, sortOrder, style, thumbnailKey);

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private void Apply(
        string displayName,
        string description,
        PresetGroup group,
        int sortOrder,
        PresetStyle style,
        string? thumbnailKey
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Surface);
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Lighting);
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Mood);
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Avoid);
        ArgumentOutOfRangeException.ThrowIfNegative(sortOrder);
        DisplayName = displayName.Trim();
        Description = description.Trim();
        Group = group;
        SortOrder = sortOrder;
        Surface = style.Surface.Trim();
        Lighting = style.Lighting.Trim();
        Mood = style.Mood.Trim();
        Avoid = style.Avoid.Trim();
        RecommendedChannels = style.RecommendedChannels;
        ThumbnailKey = string.IsNullOrWhiteSpace(thumbnailKey) ? null : thumbnailKey.Trim();
    }

    private static string NormalizeKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key.Trim().ToLowerInvariant();
    }
}
