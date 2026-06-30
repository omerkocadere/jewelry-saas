using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Common;

/// <summary>
/// Catalog view of a render preset for the picker. Descriptive metadata only — the model-side recipe
/// (surface/lighting/mood/avoid) stays internal. <see cref="RecommendedChannels"/> is the one
/// "style" hint that IS exposed, because the picker uses it to highlight presets suited to the chosen channel.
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

    /// <summary>Channels this preset is designed to look best on. The picker highlights matching presets once a
    /// channel is chosen; empty means "suits any channel" (no highlight bias).</summary>
    public IReadOnlyList<AiStudioChannel> RecommendedChannels { get; init; } = [];
}
