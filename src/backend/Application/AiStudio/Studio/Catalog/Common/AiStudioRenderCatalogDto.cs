namespace KuyumSmart.Application.AiStudio.Studio.Catalog.Common;

/// <summary>
/// Everything the create flow needs to build a valid render request: the channel catalog plus the variation
/// bounds the create validator will actually enforce. One response rather than a bare channel list, because
/// the picker has two independent axes — output shape and frame count — and BOTH have to come from the server
/// for the same reason: whatever the client offers, the server must accept. A hardcoded client-side range
/// silently drifts the day the floor changes, and the jeweler meets it as a rejected render.
/// </summary>
public sealed record AiStudioRenderCatalogDto
{
    /// <summary>Every channel. All of them are pickable, and all of them resolve an existing asset's shape and
    /// cost — see the query handler.</summary>
    public required IReadOnlyList<AiStudioChannelDto> Channels { get; init; }

    /// <summary>Fewest variations a new render may request — a configurable product floor
    /// (<c>AiStudioRenderOptions</c>), not a technical limit.</summary>
    public int MinVariations { get; init; }

    /// <summary>Most variations a new render may request — a technical ceiling: the planner can compose only
    /// this many distinct scenes (<see cref="Domain.AiStudio.Studio.AiStudioChannels.MaxVariationsPerJob"/>).</summary>
    public int MaxVariations { get; init; }
}
