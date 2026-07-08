using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Common;

/// <summary>
/// Catalog view of a scene tile for the picker grid. Descriptive metadata only — the creative content
/// (scene sentence, pools, avoid, light modes) stays internal; light is drawn by the composer, never asked of
/// the user (catalog v2). <see cref="RecommendedChannels"/> IS exposed: the picker highlights tiles suited to
/// the chosen channel.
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
}
