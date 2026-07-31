using KuyumSmart.Application.AiStudio.Studio.Rendering;

namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// Turns one render request into a set of genuinely different, jewelry-grade variation prompts. The default
/// <c>DirectionComposer</c> is pure/deterministic (no LLM): the same <see cref="CreativeBrief"/> yields the
/// same set of <see cref="RenderVariation"/>s. An optional LLM-backed composer can replace it behind this seam.
/// The universal jewelry guardrails (no people, product identity preserved) and the user-direction safety filter
/// live in a shared rules layer so both composers honor them.
/// </summary>
public interface ISceneComposer
{
    IReadOnlyList<RenderVariation> Compose(CreativeBrief brief);

    /// <summary>
    /// Composes the single prompt of an iterate-edit job ("Düzenle"): apply ONE instructed change to a finished
    /// render, keep everything else — scene, composition and above all the product — exactly the same. The
    /// recipe passes through from the source asset (the look is unchanged by design), and the render path's
    /// staging/lighting directives are deliberately absent — they would contradict "keep the existing scene".
    /// </summary>
    RenderVariation ComposeEdit(EditBrief brief);
}
