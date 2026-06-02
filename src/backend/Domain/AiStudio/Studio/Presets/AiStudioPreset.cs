namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// A render style template (catalog entity). Global and SuperAdmin/seed-managed — not tenant-scoped, just
/// like <c>CreditPackage</c> and <c>SubscriptionPlan</c>. A render job binds to exactly one preset; the
/// provider turns the preset's <see cref="PresetRenderProfile"/> into the actual image instructions.
/// Soft-deactivate via <see cref="IsActive"/>: existing jobs keep their reference, but the preset can no
/// longer be selected for new jobs.
/// </summary>
public sealed class AiStudioPreset : BaseAuditableEntity<int>
{
    /// <summary>Stable, URL-safe identifier (e.g. "ecommerce-pure-white"). Unique; never localized.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>User-facing name shown in the picker (e.g. "Pure White Studio"). Not localized (DB content).</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Short marketing description of the look. Not localized (DB content).</summary>
    public string Description { get; private set; } = string.Empty;

    public PresetGroup Group { get; private set; }

    /// <summary>Ordering within a group (ascending). Ties break by <see cref="DisplayName"/>.</summary>
    public int SortOrder { get; private set; }

    /// <summary>When <c>false</c>, the preset cannot be selected for new jobs; existing jobs are unaffected.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Optional S3 key of a sample/illustration thumbnail for the picker.</summary>
    public string? ThumbnailKey { get; private set; }

    // ─── Structured model-side profile (flat columns) ──────────────────────────
    public string SceneIntent { get; private set; } = string.Empty;
    public string Lighting { get; private set; } = string.Empty;
    public CropSafety CropSafety { get; private set; }
    public decimal ConsistencyWeight { get; private set; }
    public string NegativePack { get; private set; } = string.Empty;
    public string BasePrompt { get; private set; } = string.Empty;

    private AiStudioPreset() { }

    public static AiStudioPreset Create(
        string key,
        string displayName,
        string description,
        PresetGroup group,
        int sortOrder,
        PresetRenderProfile profile,
        string? thumbnailKey = null
    )
    {
        var preset = new AiStudioPreset { Key = NormalizeKey(key) };
        preset.Apply(displayName, description, group, sortOrder, profile, thumbnailKey);
        preset.IsActive = true;
        return preset;
    }

    /// <summary>Updates every editable field except <see cref="Key"/> (the stable identifier is immutable).</summary>
    public void Update(
        string displayName,
        string description,
        PresetGroup group,
        int sortOrder,
        PresetRenderProfile profile,
        string? thumbnailKey
    ) => Apply(displayName, description, group, sortOrder, profile, thumbnailKey);

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private void Apply(
        string displayName,
        string description,
        PresetGroup group,
        int sortOrder,
        PresetRenderProfile profile,
        string? thumbnailKey
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.SceneIntent);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.Lighting);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.NegativePack);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.BasePrompt);
        ArgumentOutOfRangeException.ThrowIfNegative(sortOrder);
        ArgumentOutOfRangeException.ThrowIfLessThan(profile.ConsistencyWeight, 0m);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(profile.ConsistencyWeight, 1m);

        DisplayName = displayName.Trim();
        Description = description.Trim();
        Group = group;
        SortOrder = sortOrder;
        SceneIntent = profile.SceneIntent.Trim();
        Lighting = profile.Lighting.Trim();
        CropSafety = profile.CropSafety;
        ConsistencyWeight = profile.ConsistencyWeight;
        NegativePack = profile.NegativePack.Trim();
        BasePrompt = profile.BasePrompt.Trim();
        ThumbnailKey = string.IsNullOrWhiteSpace(thumbnailKey) ? null : thumbnailKey.Trim();
    }

    private static string NormalizeKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key.Trim().ToLowerInvariant();
    }
}
