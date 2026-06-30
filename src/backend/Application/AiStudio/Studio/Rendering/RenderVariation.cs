using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// One fully-composed variation: the positive prompt, its seed, the chosen camera <see cref="JewelryFraming"/>,
/// and the structured scene recipe (JSON) that produced it. The framing is baked into <see cref="Prompt"/> (its
/// opening sentence) AND carried here as a structured field, so the runner can persist it as audit metadata on
/// the asset (<c>AiStudioAsset.Framing</c>) — it is deliberately NOT folded into <see cref="RecipeJson"/>, which
/// stays mood-only and drives reproduce. The composer (<see cref="ISceneComposer"/>) returns one per requested
/// variation; the runner maps each into a <see cref="RenderSpec"/> (adding the shared model + output shape) and
/// persists prompt/seed/framing/recipe onto the resulting <c>AiStudioAsset</c>.
/// </summary>
public sealed record RenderVariation(string Prompt, int Seed, JewelryFraming Framing, string RecipeJson);
