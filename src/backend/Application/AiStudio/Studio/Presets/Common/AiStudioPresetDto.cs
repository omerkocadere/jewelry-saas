using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Common;

/// <summary>
/// Catalog view of a render preset for the picker. Descriptive metadata only — the model-side recipe
/// (scene/lighting/prompt/negative pack) is internal and not exposed to tenants.
/// </summary>
public sealed record AiStudioPresetDto
{
    public int Id { get; init; }
    public string Key { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public PresetGroup Group { get; init; }
    public int SortOrder { get; init; }
    public bool IsActive { get; init; }

    /// <summary>Public URL of the sample thumbnail, or null when none is set.</summary>
    public string? ThumbnailUrl { get; init; }
}
