namespace KuyumSmart.Domain.AiStudio.Studio.Scenes;

/// <summary>
/// The creative content of a scene tile — everything the composer builds prompts from, as one value shared by
/// the entity factory, the seeder and the SuperAdmin commands. Not a full prompt: the composer draws from the
/// pools per variation and layers the jewelry rules around it.
/// </summary>
/// <param name="SceneSentence">Completes "Replace the entire background and scene behind the [product] with …".</param>
/// <param name="PropPool">Scene-specific prop stylings, drawn per variation.</param>
/// <param name="PalettePool">Scene palette clauses, drawn per variation.</param>
/// <param name="Avoid">Scene-specific negatives for the closing guard.</param>
/// <param name="RecommendedChannels">Picker highlight only, never a restriction.</param>
/// <param name="CompatibleLightModes">Compatible light modes in recommendation order (first = default).</param>
/// <param name="PlacementPool">Optional scene-owned placements; null/empty means jewelry-type placements apply.
/// Tiles whose placement IS the scene (Levitation, Still Water) carry their own here, replacing the type pool.</param>
public sealed record SceneContent(
    string SceneSentence,
    IReadOnlyList<string> PropPool,
    IReadOnlyList<string> PalettePool,
    string Avoid,
    IReadOnlyList<AiStudioChannel> RecommendedChannels,
    IReadOnlyList<LightMode> CompatibleLightModes,
    IReadOnlyList<string>? PlacementPool = null
);
