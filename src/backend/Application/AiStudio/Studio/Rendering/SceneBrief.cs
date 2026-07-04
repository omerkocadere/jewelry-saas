using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>The scene-tile fields the composer needs, lifted off the <c>SceneFamily</c> entity so the composer
/// (Application/Infrastructure) does not depend on entity loading. Built by the runner. The pools are the
/// tile's per-scene variety sources (playbook §5.6): the composer draws a different prop/palette combination
/// per variation, which is what makes a tile a scene FAMILY rather than one frozen scene.</summary>
public sealed record SceneFamilyBrief(
    string Key,
    string SceneSentence,
    IReadOnlyList<string> PropPool,
    IReadOnlyList<string> PalettePool,
    string Avoid
);

/// <summary>
/// Everything the composer needs to produce a variation set (SceneBrief v2 — playbook §5.1). Channel→model/size
/// is resolved by the runner and is NOT part of the brief — the composer only shapes prompts/roles/recipes.
/// Channel is still passed so the composer can rank Auto roles and bias composition (e.g. 9:16 Story).
/// </summary>
/// <param name="JobId">Seeds the recipe draws per job (<c>StableSeed(sceneKey + jobId)</c>) — two jobs on the
/// same tile draw DIFFERENT scene combinations. The old preset-key-only seed locked every job (every tenant,
/// forever) to the same draws; this parameter is that fix.</param>
/// <param name="LightMode">The light-mood axis, independent of the scene tile (playbook §5.5 axis 2). The
/// composer expands it into the prompt's full light clause; compatibility with the tile is enforced at job
/// creation, so the composer trusts it.</param>
/// <param name="JewelryType">Drives type-aware placement and the type-specific identity lock (playbook §5.2);
/// Unknown composes type-neutral.</param>
/// <param name="PinnedRole">Non-null pins every variation to one composition role; null spreads the
/// channel-ranked role order across the set.</param>
/// <param name="Mode">Explore draws a different concrete scene per variation; Consistent draws once and holds it.</param>
/// <param name="Reproduce">When set ("generate in the style of this image"), the composer pins this recipe's
/// dimensions — placement, lighting, palette, props and the stored user direction — instead of sampling fresh
/// ones. The role still varies across variations for useful diversity. Null for a normal render.</param>
public sealed record SceneBrief(
    int JobId,
    SceneFamilyBrief Scene,
    LightMode LightMode,
    AiStudioChannel Channel,
    int VariationCount,
    JewelryType JewelryType,
    CompositionRole? PinnedRole,
    VariationMode Mode,
    string? UserDirection,
    RenderRecipe? Reproduce = null
);
