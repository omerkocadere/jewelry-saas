using KuyumSmart.Application.AiStudio.Studio.Rendering;

namespace KuyumSmart.Infrastructure.Services.AiStudio.Providers;

/// <summary>
/// One edit model's request schema. Every vendor shares a submit → poll → result-urls protocol, but the models'
/// REQUEST bodies differ sharply — even between two vendors serving the SAME model family — so a single
/// hard-coded payload cannot serve them all:
/// <list type="bullet">
///   <item>fal's Nano Banana 2 takes <c>image_urls</c> + <c>resolution</c> + <c>seed</c> + <c>safety_tolerance</c>
///   + a dedicated <c>system_prompt</c> channel.</item>
///   <item>fal's MAI-Image-2.5 takes only <c>aspect_ratio</c> + <c>num_images</c>.</item>
///   <item>kie's <c>google/nano-banana-edit</c> takes <c>image_urls</c> + <c>aspect_ratio</c> and nothing else —
///   no resolution, no seed, and no system channel at all.</item>
///   <item>kie's <c>nano-banana-2</c> takes <c>image_input</c> — a different key for the same concept.</item>
/// </list>
/// This interface is the single seam that shapes a model-agnostic <see cref="RenderSpec"/> into the
/// model-specific body: supporting a new model is adding one profile, never touching submit/poll/download.
/// </summary>
public interface IImageModelProfile
{
    /// <summary>Which vendor this profile belongs to. NOT cosmetic: both vendors ship a model whose id contains
    /// "nano-banana" (<c>fal-ai/nano-banana-2/edit</c> vs <c>google/nano-banana-edit</c>), so matching on the id
    /// alone would happily build a fal-shaped body for a kie model and get a remote validation error that names
    /// the wrong field.</summary>
    AiImageProviderKind Vendor { get; }

    /// <summary>True when this profile owns the given configured model id (matched by model family, so a version
    /// bump like <c>nano-banana-2</c> → <c>nano-banana-3</c> still resolves).</summary>
    bool CanHandle(string modelId);

    /// <summary>Whether the model accepts WebP in its image-input array. Stored objects are always WebP (the
    /// storage contract), so when false the provider re-encodes URL inputs to lossless PNG instead of passing the
    /// presigned URL through — otherwise the edit path would hand the model an input it rejects.</summary>
    bool AcceptsWebpInput { get; }

    /// <summary>Whether the model accepts a <c>data:…;base64,…</c> URI in place of a fetchable URL. fal does;
    /// kie does NOT — it answers <c>image_urls file type not supported</c> (verified against the live API,
    /// 2026-08-15). When false the provider cannot inline in-memory bytes and fails fast with a clear log
    /// instead of shaping a request the vendor will reject.</summary>
    bool AcceptsInlineImageData { get; }

    /// <summary>Builds the model-specific request input. The profile owns EVERY key name, so kie's
    /// <c>image_input</c> vs <c>image_urls</c> difference never reaches the orchestrator. What the returned
    /// object becomes on the wire is the dialect's business: fal posts it as the whole body, kie nests it under
    /// <c>input</c> alongside the model id.</summary>
    object BuildInput(RenderSpec spec, IReadOnlyList<string> imageRefs);
}

/// <summary>
/// Resolves the profile for a (vendor, model id) pair. All registered profiles are injected; the first whose
/// vendor matches AND whose <see cref="IImageModelProfile.CanHandle"/> matches wins. Returns null for an
/// unrecognised id (a misconfiguration) so the provider surfaces a clean failure + log rather than a wrong body.
/// </summary>
public sealed class ImageModelCatalog(IEnumerable<IImageModelProfile> profiles)
{
    private readonly IReadOnlyList<IImageModelProfile> profiles = [.. profiles];

    public IImageModelProfile? Resolve(AiImageProviderKind vendor, string modelId) =>
        profiles.FirstOrDefault(profile => profile.Vendor == vendor && profile.CanHandle(modelId));
}

/// <summary>
/// Maps a master width:height to the nearest <c>aspect_ratio</c> a model exposes. Every channel today resolves
/// to 4:5 / 9:16 / 1:1 / 16:9; a model listing all four hits them exactly, one lacking 4:5 snaps to its closest
/// (3:4). Nearest-by-ratio (rather than passing the model's <c>"auto"</c>) keeps the output cropped to the
/// channel's shape — a 9:16 Story must not come back square — and stays correct if a channel size that isn't an
/// exact enum member is ever added.
/// </summary>
internal static class AspectRatio
{
    internal static string Nearest(int width, int height, IReadOnlyList<(string Label, double Ratio)> supported)
    {
        var target = (double)width / height;
        return supported.MinBy(candidate => Math.Abs(candidate.Ratio - target)).Label;
    }
}

/// <summary>
/// Print/4K scaling policy — ours, not any vendor's. Kept beside the profiles because it is the same kind of
/// pure mapping, and shared so both dialects agree on what the configured long-edge target means before each
/// encodes it the way its model expects (fal takes a free-form factor, Topaz only "1"/"2"/"4").
/// </summary>
internal static class UpscaleFactor
{
    /// <summary>The factor that lands a <paramref name="sourceLongEdge"/>-px source on
    /// <paramref name="targetLongEdge"/>, clamped ×1–×4: below ×1 would ask the upscaler to DOWNscale (only
    /// reachable with an oversized source — the AlreadyUpscaled create guard blocks the normal path), and beyond
    /// ×4 the model invents more detail than jewelry identity can afford.</summary>
    internal static double For(int sourceLongEdge, int targetLongEdge) =>
        Math.Clamp((double)targetLongEdge / sourceLongEdge, 1d, 4d);
}
