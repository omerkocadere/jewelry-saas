using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>The scene-tile fields the composer needs, copied off the <c>SceneFamily</c> entity by the runner.
/// The composer draws one prop, palette and light per variation from the pools (playbook §5.6).
/// <c>PlacementPool</c> is usually empty (jewelry-type placements apply); tiles like Levitation and Still Water
/// carry their own placements here, which replace the type pool.</summary>
public sealed record SceneFamilyBrief(
    string Key,
    string SceneSentence,
    IReadOnlyList<string> PropPool,
    IReadOnlyList<string> PalettePool,
    string Avoid,
    IReadOnlyList<LightMode> LightModes,
    IReadOnlyList<string> PlacementPool
);

/// <summary>
/// Everything the composer needs to build a variation set (playbook §5.1). Model and output size are the
/// runner's job, not part of the brief; Channel is passed only to rank roles and bias composition.
/// </summary>
/// <param name="JobId">Seeds the recipe draws — two jobs on the same tile draw different combinations.</param>
/// <param name="JewelryType">Drives type-aware placement and the identity lock; Unknown is type-neutral.</param>
/// <param name="PinnedRole">Non-null pins every variation to one role; null spreads the channel's role order.</param>
/// <param name="Mode">Explore draws a new combination per variation; Consistent draws once and holds it.</param>
/// <param name="Reproduce">"Generate in this style": pins the source recipe instead of drawing fresh.
/// Roles still vary. Null for a normal render.</param>
public sealed record SceneBrief(
    int JobId,
    SceneFamilyBrief Scene,
    AiStudioChannel Channel,
    int VariationCount,
    JewelryType JewelryType,
    CompositionRole? PinnedRole,
    VariationMode Mode,
    string? UserDirection,
    RenderRecipe? Reproduce = null
);
