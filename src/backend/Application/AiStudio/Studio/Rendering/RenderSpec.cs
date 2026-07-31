using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// The fully-resolved render instructions for ONE variation handed to an <see cref="IAiImageProvider"/>: the
/// composed positive prompt, its seed, and the resolved model + output shape/quality. <see cref="Prompt"/> and
/// <see cref="Seed"/> vary per variation (they come from a <see cref="RenderVariation"/> produced by the
/// <see cref="ISceneComposer"/>); <see cref="ModelId"/>/<see cref="Width"/>/<see cref="Height"/>/<see cref="Tier"/>
/// are resolved once by the runner from the job's channel→tier (<c>AiStudioChannels</c> +
/// <c>AiStudioOptions.ModelForTier</c>), so they are identical on every spec in a job.
/// </summary>
/// <param name="Prompt">Fully composed per-variation prompt.</param>
/// <param name="Seed">Per-variation seed so each render is distinct and reproducible.</param>
/// <param name="ModelId">fal model id resolved from the channel's tier (e.g. <c>fal-ai/nano-banana-2/edit</c>).</param>
/// <param name="Width">Master output width in px (channel-defined). fal edit models expose no exact pixel size,
/// so the provider maps this width:height RATIO to the model's <c>aspect_ratio</c> enum.</param>
/// <param name="Height">Master output height in px (channel-defined); see <see cref="Width"/>.</param>
/// <param name="Tier">Quality tier (channel-defined). The provider maps it to the model's resolution knob —
/// e.g. Nano Banana renders Premium at <c>2K</c>, Social at <c>1K</c>.</param>
/// <param name="SystemPrompt">Deterministic identity/protection instructions composed separately from
/// <see cref="Prompt"/>, so the LLM-planned creative prompt never has to smuggle lock-down rules inline. Sent on
/// a dedicated <c>system_prompt</c> channel by models that support it (Nano Banana); omitted entirely when null
/// or blank, and never sent to a model without support (MAI-Image-2.5).</param>
public sealed record RenderSpec(
    string Prompt,
    int Seed,
    string ModelId,
    int Width,
    int Height,
    AiImageTier Tier,
    string? SystemPrompt = null
);
