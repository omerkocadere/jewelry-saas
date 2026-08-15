namespace KuyumSmart.Domain.AiStudio.Studio.Directions;

/// <summary>
/// One loose creative DIRECTION of the AI Studio catalog (spec §4) — a "world" the model reinterprets on every
/// generation, NOT a frozen scene. Replaces the old <c>SceneFamily</c> (which carried rigid prop/palette/light
/// pools the composer drew from independently, the root cause of contradictory prompts). Global, SuperAdmin/seed
/// managed, not tenant-scoped. The hidden <c>auto</c> row (IsActive=false) is the provenance record used when the
/// jeweler picks no direction.
/// </summary>
public sealed class CreativeDirection : BaseAuditableEntity<int>
{
    /// <summary>Stable, URL-safe identifier (e.g. "dark-luxury"). Unique; never localized.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Picker title. English DB fallback; localized via AppTranslations (AiStudio.Direction.{key}.DisplayName).</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Short description of the world. Localized like <see cref="DisplayName"/>.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Ordering of the flat picker grid (ascending). Ties break by <see cref="DisplayName"/>.</summary>
    public int SortOrder { get; private set; }

    /// <summary>When <c>false</c>, hidden from the picker for new jobs (the <c>auto</c> row is always false).</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Optional S3 key of the picker cover. Only <see cref="SetThumbnail"/> writes it.</summary>
    public string? ThumbnailKey { get; private set; }

    /// <summary>The loose "world" clause the composer drops into the prompt — one sentence, NOT a rigid recipe
    /// (spec §5). The model fills the concrete props/palette/light itself.</summary>
    public string DirectionSentence { get; private set; } = string.Empty;

    /// <summary>Direction-specific negatives folded into the prompt's closing guard (universal no-people/identity
    /// rules live in the composer, not here).</summary>
    public string Avoid { get; private set; } = string.Empty;

    /// <summary>Whether the piece sits on a tangible surface in this world. Drives the composer's grounding /
    /// contact-shadow / reflection clause — the physical fact <see cref="DirectionSentence"/> states in prose but
    /// cannot state reliably enough to build a prompt on.</summary>
    public SurfaceMode SurfaceMode { get; private set; }

    /// <summary>How much of the frame the piece should occupy here. Drives the composer's scale clause — a
    /// packshot and an editorial spread need opposite answers, and neither can be inferred from
    /// <see cref="DirectionSentence"/> (see <see cref="SubjectScale"/>).</summary>
    public SubjectScale SubjectScale { get; private set; }

    private CreativeDirection() { }

    public static CreativeDirection Create(
        string key,
        string displayName,
        string description,
        int sortOrder,
        string directionSentence,
        string avoid,
        SurfaceMode surfaceMode = SurfaceMode.Grounded,
        SubjectScale subjectScale = SubjectScale.Balanced
    )
    {
        var direction = new CreativeDirection { Key = NormalizeKey(key) };
        direction.Apply(displayName, description, sortOrder, directionSentence, avoid, surfaceMode, subjectScale);
        return direction;
    }

    public void Update(
        string displayName,
        string description,
        int sortOrder,
        string directionSentence,
        string avoid,
        SurfaceMode surfaceMode = SurfaceMode.Grounded,
        SubjectScale subjectScale = SubjectScale.Balanced
    ) => Apply(displayName, description, sortOrder, directionSentence, avoid, surfaceMode, subjectScale);

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    public void SetThumbnail(string? key) => ThumbnailKey = string.IsNullOrWhiteSpace(key) ? null : key.Trim();

    private void Apply(
        string displayName,
        string description,
        int sortOrder,
        string directionSentence,
        string avoid,
        SurfaceMode surfaceMode,
        SubjectScale subjectScale
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(directionSentence);
        ArgumentException.ThrowIfNullOrWhiteSpace(avoid);
        ArgumentOutOfRangeException.ThrowIfNegative(sortOrder);

        DisplayName = displayName.Trim();
        Description = description.Trim();
        SortOrder = sortOrder;
        DirectionSentence = directionSentence.Trim();
        Avoid = avoid.Trim();
        SurfaceMode = surfaceMode;
        SubjectScale = subjectScale;
    }

    private static string NormalizeKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key.Trim().ToLowerInvariant();
    }
}
