using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// One fal.ai edit model's request schema. fal models share the queue protocol (submit → poll → response_url)
/// and the <c>{ images: [{ url }] }</c> response shape, but their REQUEST bodies differ sharply, so a single
/// hard-coded payload cannot serve them all:
/// <list type="bullet">
///   <item>Nano Banana 2 takes <c>resolution</c> (a 1K/2K/4K bucket) + <c>aspect_ratio</c> + <c>seed</c> +
///   <c>safety_tolerance</c>.</item>
///   <item>MAI-Image-2.5 takes only <c>aspect_ratio</c> + <c>num_images</c> and exposes none of the rest.</item>
/// </list>
/// Neither model has the <c>image_size</c> width/height we used to send — fal silently ignored it, so every
/// render quietly ran at the model's default (1K, "auto" aspect) instead of the channel's tier/shape. This
/// interface is the single seam that shapes a model-agnostic <see cref="RenderSpec"/> into the model-specific
/// body: supporting a new model is adding one <see cref="IFalEditModel"/>, never touching the provider's
/// submit/poll/download machinery.
/// </summary>
public interface IFalEditModel
{
    /// <summary>True when this profile owns the given configured fal model id (matched by model family, so a
    /// version bump like <c>.../nano-banana-2/edit</c> → <c>.../nano-banana-3/edit</c> still resolves).</summary>
    bool CanHandle(string modelId);

    /// <summary>Whether the model accepts WebP in <c>image_urls</c>. Stored objects are always WebP (the storage
    /// contract), so when false the provider re-encodes URL inputs to lossless PNG data URIs instead of passing
    /// the presigned URL through — otherwise the edit path would hand the model an input it rejects.</summary>
    bool AcceptsWebpInput { get; }

    /// <summary>Builds the model-specific edit request body. <paramref name="imageUrls"/> is the shared input
    /// set — presigned URLs for stored objects, base64 data URIs for in-memory bytes; fal accepts both in
    /// <c>image_urls</c> (one cleaned product today; reference / multi-product later).
    /// <paramref name="spec"/> carries the per-variation prompt + seed and the resolved output aspect/tier.</summary>
    object BuildRequestBody(RenderSpec spec, IReadOnlyList<string> imageUrls);
}

/// <summary>
/// Maps a master width:height to the nearest <c>aspect_ratio</c> a model exposes. Every channel today resolves
/// to 4:5 / 9:16 / 1:1 / 16:9; Nano Banana lists all four exactly, MAI lacks 4:5 so it snaps to its closest
/// (3:4). Nearest-by-ratio (rather than passing the model's <c>"auto"</c>) keeps the output cropped to the
/// channel's shape — a 9:16 Story must not come back square — and stays correct if a channel size that isn't an
/// exact enum member is ever added.
/// </summary>
internal static class FalAspectRatio
{
    internal static string Nearest(int width, int height, IReadOnlyList<(string Label, double Ratio)> supported)
    {
        var target = (double)width / height;
        return supported.MinBy(candidate => Math.Abs(candidate.Ratio - target)).Label;
    }
}

/// <summary>
/// Nano Banana 2 (<c>fal-ai/nano-banana-2/edit</c>) — the default edit model: native multi-resolution
/// (1K/2K/4K, no upscaling), up to 14 reference images, and a server-side moderation pass tuned by
/// <c>safety_tolerance</c>. <c>seed</c> IS in fal's input schema (verified against the live API page,
/// 2026-07-02) so we send it — but the underlying Gemini image family documents NO determinism guarantee
/// (autoregressive; Google's own forum reproduces different outputs for identical fixed-seed requests), so seed
/// is provenance/best-effort only: look-consistency comes from the stored RecipeV2, never from the seed
/// (AI-JEWELRY-IMAGE-PLAYBOOK.md §4.5). Output size is the coarse <c>resolution</c> bucket (the model has no
/// exact width/height knob): Premium-tier channels render at 2K, social-tier at 1K — matching the channel
/// table's documented intent. <c>safety_tolerance</c> is read live from options so it stays hot-reloadable.
/// </summary>
public sealed class NanoBananaEditModel(IOptionsMonitor<AiStudioOptions> options) : IFalEditModel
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

    public bool CanHandle(string modelId) => modelId.Contains("nano-banana", StringComparison.OrdinalIgnoreCase);

    public bool AcceptsWebpInput => true;

    public object BuildRequestBody(RenderSpec spec, IReadOnlyList<string> imageUrls)
    {
        var body = new Dictionary<string, object?>
        {
            ["prompt"] = spec.Prompt,
            ["image_urls"] = imageUrls,
            ["num_images"] = 1,
            ["aspect_ratio"] = FalAspectRatio.Nearest(spec.Width, spec.Height, AspectRatios),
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
/// MAI-Image-2.5 (<c>microsoft/mai-image-2.5/edit</c>). Minimal schema: <c>prompt</c> + <c>image_urls</c> +
/// <c>aspect_ratio</c> + <c>num_images</c> + <c>output_format</c>. It has NO <c>seed</c>, <c>safety_tolerance</c>
/// or <c>resolution</c> — it picks its own output size and moderates server-side, non-configurably — so this
/// profile simply never sends those knobs (sending them previously is what tripped its 422 "could not process"
/// validation). Its enum lacks 4:5, so portrait channels snap to the nearest 3:4 via <see cref="FalAspectRatio"/>.
/// </summary>
public sealed class MaiImageEditModel : IFalEditModel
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

    public bool CanHandle(string modelId) => modelId.Contains("mai-image", StringComparison.OrdinalIgnoreCase);

    // A WebP input trips the same misleading 422 as the unsupported knobs — the failure is the image,
    // mis-reported on the prompt field (see FalAiImageProvider.RemoveBackgroundAsync's PNG-superset note).
    public bool AcceptsWebpInput => false;

    public object BuildRequestBody(RenderSpec spec, IReadOnlyList<string> imageUrls) =>
        new
        {
            prompt = spec.Prompt,
            image_urls = imageUrls,
            num_images = 1,
            aspect_ratio = FalAspectRatio.Nearest(spec.Width, spec.Height, AspectRatios),
            output_format = "png", // lossless transport; the provider re-encodes to WebP
        };
}

/// <summary>
/// Resolves the <see cref="IFalEditModel"/> profile for a configured fal model id. All registered profiles are
/// injected; the first whose <see cref="IFalEditModel.CanHandle"/> matches wins. Returns null for an unrecognised
/// model id (a misconfiguration) so the provider surfaces a clean failure + log rather than shaping a wrong body.
/// </summary>
public sealed class FalEditModelResolver(IEnumerable<IFalEditModel> models)
{
    private readonly IReadOnlyList<IFalEditModel> models = [.. models];

    public IFalEditModel? Resolve(string modelId) => models.FirstOrDefault(model => model.CanHandle(modelId));
}
