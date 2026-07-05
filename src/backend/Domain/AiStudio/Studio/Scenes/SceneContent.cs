namespace KuyumSmart.Domain.AiStudio.Studio.Scenes;

/// <summary>
/// The creative content of a scene tile — everything the composer builds prompts from, bundled into one value
/// so the entity factory, the seeder and the SuperAdmin edit commands stay readable. Mapped as flat/JSON
/// columns on the scene table. This is NOT a full prompt: the composer draws from the pools per variation and
/// layers the jewelry intelligence (type placement, identity lock, light clause, guardrails) around it.
/// </summary>
/// <param name="SceneSentence">Concrete scene clause completing "Replace the entire background and scene behind
/// the [product] with …" — materials and mood in one visual sentence.</param>
/// <param name="PropPool">Scene-specific, concrete prop stylings (drawn per variation; ≤3 props per JCK).</param>
/// <param name="PalettePool">Scene-appropriate palette clauses (drawn per variation; carries the colour
/// variants for colour-identity tiles).</param>
/// <param name="Avoid">Scene-specific negatives for the closing guard. Universal no-human / identity rules
/// live in the composer's shared guardrails, not here.</param>
/// <param name="RecommendedChannels">Channels this tile suits — picker highlight, never a restriction.</param>
/// <param name="CompatibleLightModes">Light modes that suit this scene, in recommendation order (first = the
/// tile's natural default). Enforced at job creation.</param>
public sealed record SceneContent(
    string SceneSentence,
    IReadOnlyList<string> PropPool,
    IReadOnlyList<string> PalettePool,
    string Avoid,
    IReadOnlyList<AiStudioChannel> RecommendedChannels,
    IReadOnlyList<LightMode> CompatibleLightModes
);
