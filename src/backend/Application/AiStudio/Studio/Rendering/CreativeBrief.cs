using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// Everything the composer needs to build a variation set (spec §5, Motor v2): the chosen
/// <see cref="DirectionBrief"/>, plus channel/type/user-direction, and the planner's per-variation
/// <see cref="CreativeScenePlan"/>s — the creative layer the composer turns into concrete prompts. The composer
/// itself owns only the deterministic layer (identity, angle, grounding, final prompt assembly).
/// </summary>
/// <param name="JobId">Seeds per-variation seeds so two jobs differ.</param>
/// <param name="Direction">The chosen direction's world sentence, avoid clause and surface mode.</param>
/// <param name="Plans">One creative plan per variation, in order, produced by <see cref="ICreativeSetPlanner"/>
/// (or its fallback). The composer consumes <c>Plans[i]</c> for variation <c>i</c> — it never invents its own.</param>
/// <param name="Reproduce">"Generate in this style": pins the source recipe's plan + angle instead of assigning
/// fresh. The source recipe's user direction is a FALLBACK, not pinned — the new job's own
/// <see cref="UserDirection"/> wins when supplied, and only falls back to the source's when the new job
/// supplies none. Null for a normal render.</param>
/// <param name="HasSceneReference">True when the render call will carry the reference render itself as a SECOND
/// image input beside the product photo. The composer only needs to know it will be there — the URL is the
/// runner's business — because Gemini exposes no API-level way to label an image's role (object vs style
/// reference); the prompt text is the ONLY mechanism, so the prose has to name which image is which.
/// <para>Set independently of <see cref="Reproduce"/>: a recipe can pin the look while carrying no reference
/// key at all (an older recipe, or a source that never had one), and then the prose must not point at an image
/// the request does not carry.</para></param>
public sealed record CreativeBrief(
    int JobId,
    DirectionBrief Direction,
    AiStudioChannel Channel,
    int VariationCount,
    JewelryType JewelryType,
    MetalColour MetalColour,
    string? UserDirection,
    IReadOnlyList<CreativeScenePlan> Plans,
    RenderRecipe? Reproduce = null,
    bool HasSceneReference = false
);
