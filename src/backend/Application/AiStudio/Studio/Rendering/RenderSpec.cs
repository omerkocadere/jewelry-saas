using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>
/// The fully-resolved render instructions for ONE variation handed to an <see cref="IAiImageProvider"/>: the
/// composed positive prompt, its seed, and the resolved model + master output size. <see cref="Prompt"/> and
/// <see cref="Seed"/> vary per variation (they come from a <see cref="RenderVariation"/> produced by the
/// <see cref="ISceneComposer"/>); <see cref="ModelId"/>/<see cref="Width"/>/<see cref="Height"/> are resolved
/// once by the runner from the job's channel→tier (<c>AiStudioChannels</c> + <c>AiStudioOptions.ModelForTier</c>),
/// so they are identical on every spec in a job.
/// </summary>
/// <param name="Prompt">Fully composed per-variation prompt.</param>
/// <param name="Seed">Per-variation seed so each render is distinct and reproducible.</param>
/// <param name="ModelId">fal model id resolved from the channel's tier (e.g. <c>fal-ai/nano-banana-2/edit</c>).</param>
/// <param name="Width">Master output width in px (channel-defined), sent to the provider as <c>image_size</c>.</param>
/// <param name="Height">Master output height in px (channel-defined).</param>
public sealed record RenderSpec(string Prompt, int Seed, string ModelId, int Width, int Height);
