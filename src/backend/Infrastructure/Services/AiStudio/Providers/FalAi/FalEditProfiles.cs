using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio.Providers.FalAi;

/// <summary>
/// Nano Banana 2 on fal (<c>fal-ai/nano-banana-2/edit</c>) — the default edit model: native multi-resolution
/// (1K/2K/4K, no upscaling), up to 14 reference images, and a server-side moderation pass tuned by
/// <c>safety_tolerance</c>. <c>seed</c> IS in fal's input schema (verified against the live API page,
/// 2026-07-02) so we send it — but the underlying Gemini image family documents NO determinism guarantee
/// (autoregressive; Google's own forum reproduces different outputs for identical fixed-seed requests), so seed
/// is provenance/best-effort only: look-consistency comes from the stored RecipeV2, never from the seed
/// (AI-JEWELRY-IMAGE-PLAYBOOK.md §4.5). Output size is the coarse <c>resolution</c> bucket (the model has no
/// exact width/height knob): Premium-tier channels render at 2K, social-tier at 1K — matching the channel
/// table's documented intent. <c>safety_tolerance</c> is read live from options so it stays hot-reloadable.
/// </summary>
public sealed class FalNanoBananaEditProfile(IOptionsMonitor<AiStudioOptions> options) : IImageModelProfile
{
    // Nano's aspect_ratio enum, realistic subset. The extreme panoramas it also accepts (21:9, 4:1, 8:1, …) are
    // omitted on purpose: a normal portrait/landscape must never mis-snap to a banner ratio.
    private static readonly (string Label, double Ratio)[] AspectRatios =
    [
        ("16:9", 16d / 9),
        ("3:2", 3d / 2),
        ("4:3", 4d / 3),
        ("5:4", 5d / 4),
        ("1:1", 1d),
        ("4:5", 4d / 5),
        ("3:4", 3d / 4),
        ("2:3", 2d / 3),
        ("9:16", 9d / 16),
    ];

    public AiImageProviderKind Vendor => AiImageProviderKind.FalAi;

    public bool CanHandle(string modelId) => modelId.Contains("nano-banana", StringComparison.OrdinalIgnoreCase);

    public bool AcceptsWebpInput => true;

    public bool AcceptsInlineImageData => true;

    public object BuildInput(RenderSpec spec, IReadOnlyList<string> imageRefs)
    {
        var body = new Dictionary<string, object?>
        {
            ["prompt"] = spec.Prompt,
            ["image_urls"] = imageRefs,
            ["num_images"] = 1,
            ["aspect_ratio"] = AspectRatio.Nearest(spec.Width, spec.Height, AspectRatios),
            ["resolution"] = spec.Tier == AiImageTier.Premium ? "2K" : "1K",
            ["seed"] = spec.Seed,
            ["output_format"] = "png", // lossless transport; the provider re-encodes to WebP
            ["safety_tolerance"] = options.CurrentValue.FalAi.SafetyTolerance,
        };

        // The deterministic identity/protection layer rides on its own channel — separate from the LLM-planned
        // creative prompt — so it's added only when the caller actually composed one; an absent/blank value is
        // omitted entirely rather than sent as an empty string fal would still parse as an (empty) instruction.
        if (!string.IsNullOrWhiteSpace(spec.SystemPrompt))
            body["system_prompt"] = spec.SystemPrompt;

        return body;
    }
}

/// <summary>
/// MAI-Image-2.5 on fal (<c>microsoft/mai-image-2.5/edit</c>) — an alternative edit model, NOT registered in DI
/// (see <c>AiStudioServiceExtensions</c>): Nano Banana 2 is the model both tiers run on. Kept because its schema
/// is verified rather than guessed, so switching to it is a one-line registration plus a config change instead of
/// another round of trial-and-error against the live API. Until then the catalog will not resolve its id.
/// Minimal schema: <c>prompt</c> + <c>image_urls</c>
/// + <c>aspect_ratio</c> + <c>num_images</c> + <c>output_format</c>. It has NO <c>seed</c>,
/// <c>safety_tolerance</c> or <c>resolution</c> — it picks its own output size and moderates server-side,
/// non-configurably — so this profile simply never sends those knobs (sending them previously is what tripped its
/// 422 "could not process" validation). Its enum lacks 4:5, so portrait channels snap to the nearest 3:4.
/// </summary>
public sealed class FalMaiImageEditProfile : IImageModelProfile
{
    private static readonly (string Label, double Ratio)[] AspectRatios =
    [
        ("16:9", 16d / 9),
        ("3:2", 3d / 2),
        ("4:3", 4d / 3),
        ("1:1", 1d),
        ("3:4", 3d / 4),
        ("2:3", 2d / 3),
        ("9:16", 9d / 16),
    ];

    public AiImageProviderKind Vendor => AiImageProviderKind.FalAi;

    public bool CanHandle(string modelId) => modelId.Contains("mai-image", StringComparison.OrdinalIgnoreCase);

    // A WebP input trips the same misleading 422 as the unsupported knobs — the failure is the image,
    // mis-reported on the prompt field (see the PNG-superset note in QueuedAiImageProvider).
    public bool AcceptsWebpInput => false;

    public bool AcceptsInlineImageData => true;

    public object BuildInput(RenderSpec spec, IReadOnlyList<string> imageRefs) =>
        new
        {
            prompt = spec.Prompt,
            image_urls = imageRefs,
            num_images = 1,
            aspect_ratio = AspectRatio.Nearest(spec.Width, spec.Height, AspectRatios),
            output_format = "png", // lossless transport; the provider re-encodes to WebP
        };
}
