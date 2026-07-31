namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Where the jeweler will publish the generated image. This is the ONLY surface-level choice the user makes
/// about output shape — it is deliberately framed as "where will you use this?" rather than a technical
/// aspect-ratio/quality question. A channel deterministically resolves to an aspect ratio, a quality
/// <see cref="AiImageTier"/> (which model + credit cost), and master output dimensions. fal edit models
/// expose no exact pixel size, so the provider maps those dimensions' RATIO to the model's
/// <c>aspect_ratio</c> and the tier to its <c>resolution</c> bucket. The creative direction (how the image
/// looks) is a fully independent axis.
/// </summary>
public enum AiStudioChannel
{
    /// <summary>Instagram feed post — 4:5 portrait, social tier.</summary>
    InstagramFeed = 0,

    /// <summary>Instagram Story / Reels cover — 9:16 portrait, social tier.</summary>
    StoryReels = 1,

    /// <summary>Square share (WhatsApp / Facebook / general) — 1:1, social tier.</summary>
    Square = 2,

    /// <summary>Website / banner — 16:9 landscape, social tier.</summary>
    Website = 3,

    /// <summary>E-commerce / marketplace product page — 1:1, premium tier (sharp, faithful).</summary>
    Ecommerce = 4,

    /// <summary>Magazine / print — 4:5 portrait, premium tier (2K master).</summary>
    Magazine = 5,
}

/// <summary>
/// Immutable per-channel recipe: target master dimensions, quality tier, and credit cost per variation.
/// Width/height express the target shape — the provider maps their RATIO to the model's <c>aspect_ratio</c>
/// (fal edit models have no exact pixel-size knob; the tier drives the <c>resolution</c> bucket). Size-only
/// exports (different px of the SAME aspect) are free downstream resizes — only a different aspect requires a
/// fresh generation.
/// </summary>
/// <param name="Channel">The channel this definition describes.</param>
/// <param name="Width">Master output width in px; the provider maps width:height RATIO to the model's <c>aspect_ratio</c>.</param>
/// <param name="Height">Master output height in px; see <see cref="Width"/>.</param>
/// <param name="Tier">Quality/cost tier implied by this channel.</param>
/// <param name="CreditCost">Credits consumed per variation on this channel (premium &gt; social). Decimal so a
/// premium variation can cost a fractional credit (1.5) without any internal unit conversion.</param>
public sealed record AiStudioChannelDefinition(
    AiStudioChannel Channel,
    int Width,
    int Height,
    AiImageTier Tier,
    decimal CreditCost
);

/// <summary>
/// Canonical channel → (aspect/size, credit cost, tier) table. Single source of truth so the credit
/// pre-check, the wallet charge, and the provider's <c>aspect_ratio</c>/<c>resolution</c> mapping all read the
/// same numbers. Credit costs — Social = 1.0, Premium = 1.5 (spec §13) — are a starting business decision;
/// revisit alongside real fal pricing. Decimal so premium is simply 1.5 credits, no internal unit trick.
/// </summary>
public static class AiStudioChannels
{
    private static readonly IReadOnlyDictionary<AiStudioChannel, AiStudioChannelDefinition> Definitions =
        new Dictionary<AiStudioChannel, AiStudioChannelDefinition>
        {
            // Social tier — ≤1080 short edge, 1.0 credit/variation.
            [AiStudioChannel.InstagramFeed] = new(AiStudioChannel.InstagramFeed, 1080, 1350, AiImageTier.Social, 1.0m),
            [AiStudioChannel.StoryReels] = new(AiStudioChannel.StoryReels, 1080, 1920, AiImageTier.Social, 1.0m),
            [AiStudioChannel.Square] = new(AiStudioChannel.Square, 1080, 1080, AiImageTier.Social, 1.0m),
            [AiStudioChannel.Website] = new(AiStudioChannel.Website, 1920, 1080, AiImageTier.Social, 1.0m),
            // Premium tier — 2K master, 1.5 credits/variation.
            [AiStudioChannel.Ecommerce] = new(AiStudioChannel.Ecommerce, 2048, 2048, AiImageTier.Premium, 1.5m),
            [AiStudioChannel.Magazine] = new(AiStudioChannel.Magazine, 2048, 2560, AiImageTier.Premium, 1.5m),
        };

    /// <summary>All channel definitions ordered by enum value (social tier first, then premium). The create-flow
    /// channel picker reads this via the API so the frontend's aspect/cost display never drifts from the charge.</summary>
    public static IReadOnlyList<AiStudioChannelDefinition> All { get; } =
    [.. Definitions.Values.OrderBy(d => d.Channel)];

    /// <summary>Resolves the definition for a channel. Throws if the enum value is unknown (programming error).</summary>
    public static AiStudioChannelDefinition Definition(AiStudioChannel channel) =>
        Definitions.TryGetValue(channel, out var def)
            ? def
            : throw new ArgumentOutOfRangeException(nameof(channel), channel, "Unknown AI Studio channel.");

    /// <summary>
    /// Flat credit cost of a Print/4K upscale job, independent of the source's channel: the work (one pixel
    /// upscale of one image) is the same whether the source was social or premium. Lives here beside the channel
    /// cost table so the create pre-check and the runner charge read the same number.
    /// </summary>
    public const decimal UpscaleCreditCost = 1.0m;

    /// <summary>Most variations one render job may produce. Canonical for the request path: the create validator
    /// bounds the request, and <c>CreativePlannerContract.ClampCount</c> caps the plan count asked of the LLM —
    /// the one call both the orchestrator and each provider client go through, so "4" is spelled once.
    /// <c>FallbackScenePlanner</c> is sized independently: it can only offer as many distinct compositions as it
    /// actually carries, so raising this constant means adding safe plans there too.</summary>
    public const int MaxVariationsPerJob = 4;

    /// <summary>Credit cost for one variation on this channel.</summary>
    public static decimal CreditCost(AiStudioChannel channel) => Definition(channel).CreditCost;

    /// <summary>Quality tier implied by this channel.</summary>
    public static AiImageTier Tier(AiStudioChannel channel) => Definition(channel).Tier;
}
