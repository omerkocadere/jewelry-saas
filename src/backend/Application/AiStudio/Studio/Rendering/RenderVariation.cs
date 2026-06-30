using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// One fully-composed variation: the positive prompt, its seed, and the structured recipe (JSON) that produced
/// it. The framing (<see cref="JewelryFraming"/>) is already baked into <see cref="Prompt"/> (its opening
/// sentence) and recorded inside <see cref="RecipeJson"/>, so it is not carried as a separate field. The composer
/// (<see cref="ISceneComposer"/>) returns one per requested variation; the runner maps each into a
/// <see cref="RenderSpec"/> (adding the shared model + output size) and persists prompt/seed/recipe onto the
/// resulting <c>AiStudioAsset</c>.
/// </summary>
public sealed record RenderVariation(string Prompt, int Seed, string RecipeJson);
