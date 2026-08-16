using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio.Providers.KieAi;

/// <summary>
/// The <c>aspect_ratio</c> enum both kie edit models accept — one list, because they accept the same one and a
/// second copy could only ever drift.
/// <para>kie's enum also lists 1:4, 4:1, 1:8 and 8:1. They are omitted on purpose, exactly as on fal: a normal
/// portrait or landscape channel must never mis-snap to a banner ratio.</para>
/// </summary>
internal static class KieAspectRatios
{
    internal static readonly (string Label, double Ratio)[] All =
    [
        ("21:9", 21d / 9),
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
}

/// <summary>
/// kie has NO separate system channel on any edit model — the schemas expose <c>prompt</c> and nothing else for
/// instructions. Our deterministic identity/protection layer (<c>JewelryIdentityRules</c>: identity lock, metal
/// colour lock, end guard) rides that channel on fal, so on kie it has to be folded into the single prompt.
/// <para>
/// It goes FIRST, and the CREATIVE half is what gets trimmed if the model's character cap is hit. That order is
/// the whole point: the identity lock is what stops a ring coming back as a different ring, so it must never be
/// the part that falls off the end. A creative prompt loses its tail sentence long before the piece loses its
/// identity.
/// </para>
/// </summary>
internal static class KiePrompt
{
    internal static string Merge(RenderSpec spec, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(spec.SystemPrompt))
            return Trim(spec.Prompt, maxChars);

        var identity = spec.SystemPrompt.Trim();

        // Identity alone over budget would mean a misconfigured rule set, not a long scene — keep it and drop
        // the creative half entirely rather than truncating the lock itself.
        if (identity.Length >= maxChars)
            return Trim(identity, maxChars);

        const string separator = "\n\n";
        // Clamped: the guard above only returns early once identity REACHES the cap, so an identity one or two
        // characters short leaves a negative budget here — and Trim's range operator throws on a negative end.
        var creativeBudget = Math.Max(0, maxChars - identity.Length - separator.Length);
        return identity + separator + Trim(spec.Prompt, creativeBudget);
    }

    private static string Trim(string value, int maxChars) =>
        value.Length <= maxChars ? value : value[..maxChars].TrimEnd();
}

/// <summary>
/// Nano Banana edit on kie (<c>google/nano-banana-edit</c>) — the previous generation, superseded by
/// <see cref="KieNanoBanana2Profile"/> for image-to-image and NOT registered in DI (see
/// <c>AiStudioServiceExtensions</c>). Kept because its schema is verified rather than guessed and it is the only
/// alternative kie edit id we have confirmed: <c>prompt</c> (≤5000 chars), <c>image_urls</c> (≤10, ≤10MB each),
/// <c>output_format</c> and <c>aspect_ratio</c>. It has no resolution bucket at all, which is why it cannot serve
/// the tier split — the reason Nano Banana 2 now covers both tiers. To use it again, register it and point
/// <c>AiStudio:KieAi:SocialModelId</c> back at the id; until then the catalog will not resolve it.
/// <para>
/// Send only keys the model actually has. kie stores whatever you post and echoes it back under
/// <c>recordInfo.param</c>, so the echo is NOT confirmation that a key was understood: a probe on 2026-08-16 sent
/// <c>width: 1080, height: 1920</c>, saw both echoed, and still got a 1024×1024 square back. An ignored knob
/// fails silently at exactly the wrong moment — the vertical Reels render that quietly comes out square.
/// </para>
/// </summary>
public sealed class KieNanoBananaEditProfile : IImageModelProfile
{
    private const int MaxPromptChars = 5000;


    public AiImageProviderKind Vendor => AiImageProviderKind.KieAi;

    // Guarded by the vendor tag, so this can stay a family match without colliding with fal's nano-banana
    // profile. Excludes "nano-banana-2", which has a different input schema and its own profile below.
    public bool CanHandle(string modelId) =>
        modelId.Contains("nano-banana", StringComparison.OrdinalIgnoreCase)
        && !modelId.Contains("nano-banana-2", StringComparison.OrdinalIgnoreCase);

    public bool AcceptsWebpInput => true;

    // Verified 2026-08-15: kie answers `{"code":500,"msg":"image_urls file type not supported"}` for a
    // data: URI. Stored objects must therefore always travel to kie by URL.
    public bool AcceptsInlineImageData => false;

    public object BuildInput(RenderSpec spec, IReadOnlyList<string> imageRefs) =>
        new
        {
            prompt = KiePrompt.Merge(spec, MaxPromptChars),
            image_urls = imageRefs,
            aspect_ratio = AspectRatio.Nearest(spec.Width, spec.Height, KieAspectRatios.All),
            output_format = "png", // lossless transport; the provider re-encodes to WebP
        };
}

/// <summary>
/// Nano Banana 2 on kie (<c>nano-banana-2</c> — the one kie id with NO vendor prefix, confirmed against the live
/// API on 2026-08-15). Runs BOTH tiers: it keeps the <c>resolution</c> bucket, so the channel table's tier intent
/// (Premium at 2K, Social at 1K) survives the vendor switch on one model. Note the input key is
/// <c>image_input</c>, NOT <c>image_urls</c> — the single easiest thing to get wrong here — and the prompt cap is
/// four times larger, so the identity lock rarely costs the scene anything.
/// <para>
/// Output SHAPE has exactly one channel: <c>aspect_ratio</c>. There is no width/height knob, and posting one is
/// worse than useless — verified 2026-08-16, a request carrying <c>width: 1080, height: 1920</c> came back
/// 1024×1024. Same trap fal had before the switch to aspect_ratio (see the deleted FalEditModels note), and it
/// only ever shows up as a silently mis-shaped render, never as an error.
/// </para>
/// </summary>
public sealed class KieNanoBanana2Profile : IImageModelProfile
{
    private const int MaxPromptChars = 20000;

    public AiImageProviderKind Vendor => AiImageProviderKind.KieAi;

    public bool CanHandle(string modelId) =>
        modelId.Contains("nano-banana-2", StringComparison.OrdinalIgnoreCase);

    public bool AcceptsWebpInput => true;

    public bool AcceptsInlineImageData => false;

    public object BuildInput(RenderSpec spec, IReadOnlyList<string> imageRefs) =>
        new
        {
            prompt = KiePrompt.Merge(spec, MaxPromptChars),
            image_input = imageRefs,
            aspect_ratio = AspectRatio.Nearest(spec.Width, spec.Height, KieAspectRatios.All),
            resolution = spec.Tier == AiImageTier.Premium ? "2K" : "1K",
            output_format = "png", // lossless transport; the provider re-encodes to WebP
        };
}
