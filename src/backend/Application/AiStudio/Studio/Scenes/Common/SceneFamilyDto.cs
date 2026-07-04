using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Common;

/// <summary>
/// Catalog view of a scene tile for the picker grid. Descriptive metadata only — the creative content
/// (scene sentence, pools, avoid) stays internal. <see cref="RecommendedChannels"/> and
/// <see cref="CompatibleLightModes"/> ARE exposed: the picker highlights tiles suited to the chosen channel
/// and only offers the light modes the tile supports (first mode = the tile's natural default).
/// </summary>
public sealed record SceneFamilyDto
{
    public int Id { get; init; }
    public string Key { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int SortOrder { get; init; }
    public bool IsActive { get; init; }

    /// <summary>The gallery shelf this tile sits on — drives the picker's category tabs.</summary>
    public SceneCategory Category { get; init; }

    /// <summary>Public URL of the tile thumbnail, or null when none is set.</summary>
    public string? ThumbnailUrl { get; init; }

    /// <summary>Channels this tile is designed to look best on. The picker highlights matching tiles once a
    /// channel is chosen; empty means "suits any channel" (no highlight bias).</summary>
    public IReadOnlyList<AiStudioChannel> RecommendedChannels { get; init; } = [];

    /// <summary>Light modes this tile supports, in recommendation order (first = the tile's natural default).
    /// The picker only offers these; the backend enforces the same rule at job creation.</summary>
    public IReadOnlyList<LightMode> CompatibleLightModes { get; init; } = [];
}
