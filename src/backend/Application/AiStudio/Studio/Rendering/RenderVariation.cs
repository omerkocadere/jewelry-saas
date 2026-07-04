using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// One fully-composed variation: the positive prompt, its seed, the chosen <see cref="CompositionRole"/>, and the
/// structured RecipeV2 (JSON) that produced it. The role shapes the prompt's composition sentence AND is carried
/// here as a structured field so the runner can persist it as audit metadata on the asset
/// (<c>AiStudioAsset.Role</c>) — it is deliberately NOT folded into <see cref="RecipeJson"/>, which drives
/// reproduce (reproduction re-varies the role per the new job). The composer (<see cref="ISceneComposer"/>)
/// returns one per requested variation; the runner maps each into a <see cref="RenderSpec"/> (adding the shared
/// model + output shape) and persists prompt/seed/role/recipe onto the resulting <c>AiStudioAsset</c>.
/// </summary>
public sealed record RenderVariation(string Prompt, int Seed, CompositionRole Role, string RecipeJson);
