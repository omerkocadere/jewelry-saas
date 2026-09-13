using System.ComponentModel.DataAnnotations;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Which <see cref="Application.Common.Interfaces.AiStudio.IAiImageProvider"/> implementation to wire.
/// Every kind is registered unconditionally, so this value can change at runtime (hot reload) and the next
/// background job picks up the new vendor without a restart.</summary>
public enum AiImageProviderKind
{
    /// <summary>Deterministic offline placeholder (default).</summary>
    Stub,

    /// <summary>Real fal.ai provider — queue API, model in the URL path (per-tier edit model, Nano Banana 2 by
    /// default, + BiRefNet v2 cutout and SeedVR2 upscale).</summary>
    FalAi,

    /// <summary>Real kie.ai provider — one fixed jobs endpoint, model in the request BODY. Same models by a
    /// different route (Nano Banana), plus Topaz upscale.</summary>
    KieAi,
}

/// <summary>
/// AI Studio provider selection + fal.ai settings. Bound from the "AiStudio" configuration section.
/// <see cref="AiImageProviderKind.Stub"/> is the default so the system runs unchanged until a key is set
/// and the provider flipped to <see cref="AiImageProviderKind.FalAi"/>.
/// </summary>
public sealed class AiStudioOptions : IValidatableObject
{
    public const string SectionName = "AiStudio";

    public AiImageProviderKind Provider { get; init; } = AiImageProviderKind.Stub;

    [ValidateObjectMembers]
    public FalAiOptions FalAi { get; init; } = new();

    /// <summary>kie.ai settings — the second image provider, config-switchable against <see cref="FalAi"/> for
    /// comparing output quality, price and availability.</summary>
    [ValidateObjectMembers]
    public KieAiOptions KieAi { get; init; } = new();

    /// <summary>Provider-neutral queue/pipeline policy shared by every vendor. Deliberately NOT duplicated per
    /// vendor: these describe OUR pipeline, so flipping <see cref="Provider"/> must not silently change how long
    /// we wait or how big a print master is.</summary>
    [ValidateObjectMembers]
    public ImageQueueOptions Queue { get; init; } = new();

    /// <summary>Anthropic (Claude) settings for the CreativeSetPlanner vision LLM. Unlike <see cref="FalAi"/>,
    /// a missing <see cref="AnthropicOptions.ApiKey"/> does NOT fail startup — the planner is best-effort and
    /// degrades to <see cref="FallbackScenePlanner"/> on any client failure, so the app must still boot without
    /// a key configured (e.g. local dev, CI).</summary>
    [ValidateObjectMembers]
    public AnthropicOptions Anthropic { get; init; } = new();

    /// <summary>OpenAI settings for the CreativeSetPlanner vision LLM — the second, config-switchable provider
    /// for A/B comparing image quality against Anthropic. Like <see cref="Anthropic"/>, a missing
    /// <see cref="OpenAiOptions.ApiKey"/> does NOT fail startup — best-effort, degrades to
    /// <see cref="FallbackScenePlanner"/> on any client failure.</summary>
    [ValidateObjectMembers]
    public OpenAiOptions OpenAi { get; init; } = new();

    /// <summary>Which <see cref="IPlannerClient"/> implementation backs <see cref="ICreativeSetPlanner"/>.</summary>
    [ValidateObjectMembers]
    public PlannerOptions Planner { get; init; } = new();

    /// <summary>
    /// Fails startup (not the first request) when the selected provider has no API key. NOTE: this runs at
    /// startup only — flipping <see cref="Provider"/> at runtime onto an unconfigured vendor cannot be caught
    /// here, and surfaces instead as a clean per-job failure (the vendor answers 401 → ProviderRejected → the
    /// job fails and refunds). <see cref="AiStudioServiceExtensions"/> logs that case explicitly when it
    /// resolves the provider, so the cause is one log line rather than a mystery.
    /// </summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var (section, apiKey) = Provider switch
        {
            AiImageProviderKind.FalAi => (nameof(FalAi), FalAi.ApiKey),
            AiImageProviderKind.KieAi => (nameof(KieAi), KieAi.ApiKey),
            _ => (null, null),
        };

        if (section is not null && string.IsNullOrWhiteSpace(apiKey))
            yield return new ValidationResult(
                $"AiStudio:Provider is {Provider} but AiStudio:{section}:ApiKey is not set. "
                    + "Set it via 'dotnet user-secrets' (development) or an environment variable (production).",
                [$"{section}.ApiKey"]
            );
    }
}

/// <summary>
/// Provider-neutral queue and pipeline policy, shared by every vendor dialect. These knobs describe OUR
/// pipeline — how long we are willing to wait, how large a print master should be, whether we cut the background
/// out — not any vendor's wire protocol. They live once, in their own <c>AiStudio:Queue</c> section, so that
/// switching <see cref="AiStudioOptions.Provider"/> cannot silently change a carefully tuned timeout, and so a
/// second vendor's options class never has to copy them.
/// </summary>
public sealed class ImageQueueOptions
{
    /// <summary>Seconds between queue-status polls.</summary>
    [Range(1, 60)]
    public int PollIntervalSeconds { get; init; } = 2;

    /// <summary>Maximum seconds to wait for a single queued request to complete before giving up. Measured per
    /// VARIATION, from that variation's own submit — a four-variation job does not get four times this.
    /// <para>
    /// The upper bound is not arbitrary: this wait is the dominant term in a job's runtime, and a job that
    /// outlives <see cref="Domain.AiStudio.Studio.AiStudioJob.StalledAfter"/> is swept and failed mid-render.
    /// Raising it past that budget would make the platform cancel and refund healthy renders, so the ceiling is
    /// pinned to it by <c>AiStudioStalenessBudgetTests</c> — move either and that test names the conflict.
    /// </para>
    /// <para>
    /// This was 180s and production said that was too tight. Of the six partially-delivered jobs on record, three
    /// lost their variation at 182s, 184s and 187s — the wall itself, not a vendor error — while the slowest job
    /// that DID deliver everything took 178s, clearing it by seconds. The comment here used to argue that a
    /// generation which has not returned in three minutes never will; the render-time distribution has too long a
    /// tail for that to hold. What the data cannot say is how much longer those three needed, because we killed
    /// them — so if failures reappear pressed against the NEW wall, the answer is not a bigger number. It means
    /// the vendor is dropping tasks, and the fix is to resubmit rather than to keep waiting.
    /// </para></summary>
    [Range(10, 300)]
    public int PollTimeoutSeconds { get; init; } = 300;

    /// <summary>Long-edge pixel target for the Print/4K master; the dialect derives its model's upscale factor
    /// from the actual source size (clamped ×1–×4) and encodes it however that vendor expects. 4096px ≈ 300 DPI
    /// at catalog/poster size.</summary>
    [Range(2048, 8192)]
    public int UpscaleTargetLongEdge { get; init; } = 4096;

    /// <summary>Forces every render to one quality tier, ignoring the one its channel resolves to. Null — the
    /// base value, and what every deployed environment inherits — means the channel decides, which is the only
    /// correct answer in production: <see cref="Domain.AiStudio.Studio.AiStudioChannels"/> declares master
    /// dimensions per channel and a 1K bucket cannot produce them (Website promises 2048 wide and would ship
    /// ~1024).
    /// <para>It exists because local iteration on prompts burns real vendor money: a 1K variation costs $0.04
    /// against 2K's $0.06. Set it to <c>Social</c> in Development only. The declared channel dimensions are NOT
    /// adjusted to match — they reach the provider as an aspect RATIO, which is unchanged, but a dev render will
    /// be smaller than the number the picker shows. Also note a 1K master makes the print upscale a ×4 job where
    /// 2K needs ×2, and the vendor bills ×4 at double — so an image rendered under this override is the wrong
    /// one to upscale.</para>
    /// <para>Here rather than in the Application <c>AiStudioRenderOptions</c>: that class shapes what the client
    /// may REQUEST and the create validator reads it, while this changes how a render EXECUTES and only
    /// <c>AiStudioJobRunner</c> reads it — the same layer that already reads every other knob in this
    /// section.</para></summary>
    public AiImageTier? TierOverride { get; init; }

    /// <summary>A/B-1 switch (playbook §2, decision 2026-07-24): skips the cutout model and edits the source
    /// image directly. Default TRUE because the cutout proved unnecessary — A/B-1 measured parity on clean
    /// photos, so the extra model call bought nothing. Re-tested 2026-09-13 as a cure for the display stand
    /// leaking into renders and it did harm: cutting the stand away also cut the band where it entered the
    /// stand's slot, and the model drew that ring open. The leak is handled by the composer's opener instead.
    /// Set to <c>false</c> to opt back into cutout-first. On the true path the source travels to the vendor as a URL and never through this server;
    /// on the false path it becomes in-memory PNG bytes, which only a vendor accepting inline image data can
    /// consume (kie.ai cannot — see <see cref="KieAiOptions"/>).</summary>
    public bool SkipBackgroundRemoval { get; init; } = true;
}

/// <summary>
/// kie.ai jobs-API settings. Unlike fal, kie exposes ONE fixed endpoint
/// (<c>POST {BaseUrl}/api/v1/jobs/createTask</c>) and the model travels as a BODY field, so the ids below are
/// pure catalog entries and never URL path segments. <see cref="ApiKey"/> is a secret — set it via
/// <c>dotnet user-secrets</c> in development or an environment variable in production
/// (<c>AiStudio__KieAi__ApiKey</c> in <c>src/backend/Api/.env</c>).
/// </summary>
public sealed class KieAiOptions
{
    // ─── Connection ───────────────────────────────────────────────────────────

    /// <summary>kie.ai API base URL. Requests go to <c>{BaseUrl}/api/v1/jobs/createTask</c> and
    /// <c>{BaseUrl}/api/v1/jobs/recordInfo?taskId=…</c>.</summary>
    public string BaseUrl { get; init; } = "https://api.kie.ai";

    /// <summary>kie.ai API key, sent as the <c>Authorization: Bearer {ApiKey}</c> header.</summary>
    public string? ApiKey { get; init; }

    // ─── Edit models (per quality tier) ──────────────────────────────────────

    /// <summary>Edit model for the Social tier. Same model as <see cref="PremiumModelId"/> — the tiers separate
    /// on its <c>resolution</c> bucket (1K vs 2K), exactly as they do on fal, not on two different models. The
    /// older <c>google/nano-banana-edit</c> was the Social pick until 2026-08-15; Nano Banana 2 supersedes it for
    /// image-to-image and, unlike it, carries a resolution knob at all, so the tier intent survives here.</summary>
    public string SocialModelId { get; init; } = "nano-banana-2";

    /// <summary>Edit model for the Premium tier. <c>nano-banana-2</c> — verified against the live API on
    /// 2026-08-15 — is the one kie id carrying NO vendor prefix. It takes <c>image_input</c> (not
    /// <c>image_urls</c>), a 1K/2K/4K <c>resolution</c> bucket and a prompt up to 20000 chars.</summary>
    public string PremiumModelId { get; init; } = "nano-banana-2";

    /// <summary>Resolves the edit model id for a tier.</summary>
    public string ModelForTier(Domain.AiStudio.Studio.AiImageTier tier) =>
        tier == Domain.AiStudio.Studio.AiImageTier.Premium ? PremiumModelId : SocialModelId;

    // ─── Background removal ───────────────────────────────────────────────────

    /// <summary>Background-removal model. Blank by default and NOT wired: kie rejects a base64 data URI outright
    /// (<c>image_urls file type not supported</c>, verified 2026-08-15), so a cutout produced in memory has no
    /// way to reach a kie edit model afterwards. With the default <c>AiStudio:Queue:SkipBackgroundRemoval=true</c>
    /// the cutout path is never taken; enabling it while kie is selected fails fast with a clear error rather
    /// than a remote 500.</summary>
    public string BackgroundRemovalModelId { get; init; } = string.Empty;

    // ─── Print/4K upscale ─────────────────────────────────────────────────────

    /// <summary>Pixel-upscale model. Topaz is the deliberate pick over <c>recraft/crisp-upscale</c>, which takes
    /// no factor parameter at all and therefore cannot honour
    /// <see cref="ImageQueueOptions.UpscaleTargetLongEdge"/>. Its <c>upscale_factor</c> is a STRING enum limited
    /// to <c>"1"</c>/<c>"2"</c>/<c>"4"</c>, so the dialect snaps the computed factor to the nearest of those.</summary>
    public string UpscaleModelId { get; init; } = "topaz/image-upscale";
}

/// <summary>Anthropic Messages API settings for <see cref="AnthropicPlannerClient"/>. <see cref="ApiKey"/> is a
/// secret — set via <c>dotnet user-secrets</c> in development or an environment variable in production
/// (<c>AiStudio__Anthropic__ApiKey</c> in <c>src/backend/Api/.env</c>).</summary>
public sealed class AnthropicOptions
{
    /// <summary>Anthropic API base URL. Requests go to <c>{BaseUrl}/v1/messages</c>.</summary>
    public string BaseUrl { get; init; } = "https://api.anthropic.com";

    /// <summary>Anthropic API key, sent as the <c>x-api-key</c> header. Left unset by default —
    /// <see cref="AnthropicPlannerClient"/> fails soft (returns null) and the planner falls back.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Model id for the CreativeSetPlanner. Haiku 4.5 — fast/cheap, sufficient for the bounded
    /// creative-layer planning task (vision + 6 short string fields per scene).</summary>
    public string Model { get; init; } = "claude-haiku-4-5-20251001";

    /// <summary>Response token ceiling — generous enough for 4 plans' worth of tool-call JSON without
    /// risking truncation, cheap enough that a runaway response doesn't matter.</summary>
    [Range(256, 8192)]
    public int MaxTokens { get; init; } = 2048;
}

/// <summary>OpenAI Chat Completions API settings for <see cref="OpenAiPlannerClient"/>. <see cref="ApiKey"/> is a
/// secret — set via <c>dotnet user-secrets</c> in development or an environment variable in production
/// (<c>AiStudio__OpenAi__ApiKey</c> in <c>src/backend/Api/.env</c>).</summary>
public sealed class OpenAiOptions
{
    /// <summary>OpenAI API base URL. Requests go to <c>{BaseUrl}/v1/chat/completions</c>.</summary>
    public string BaseUrl { get; init; } = "https://api.openai.com";

    /// <summary>OpenAI API key, sent as the <c>Authorization: Bearer {ApiKey}</c> header. Left unset by
    /// default — <see cref="OpenAiPlannerClient"/> fails soft (returns null) and the planner falls back.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Model id for the CreativeSetPlanner. gpt-5-mini — cheap/fast reasoning model, sufficient for
    /// the bounded creative-layer planning task (vision + 6 short string fields per scene).</summary>
    public string Model { get; init; } = "gpt-5-mini";

    /// <summary>Response token ceiling — generous enough for 4 plans' worth of structured-output JSON without
    /// risking truncation, cheap enough that a runaway response doesn't matter.</summary>
    [Range(256, 8192)]
    public int MaxTokens { get; init; } = 2048;

    /// <summary>Reasoning effort for gpt-5* models only — planning is not deep reasoning, so the low tier keeps
    /// latency/cost down. Ignored (omitted from the wire request) for non-gpt-5 models, which reject the
    /// parameter entirely.</summary>
    public string ReasoningEffort { get; init; } = "low";
}

/// <summary>Which <see cref="IPlannerClient"/> implementation backs <see cref="ICreativeSetPlanner"/> — a config
/// switch for A/B comparing image quality across vision-LLM providers.</summary>
public enum PlannerProvider
{
    /// <summary>Anthropic Claude via <see cref="AnthropicPlannerClient"/> (default).</summary>
    Anthropic,

    /// <summary>OpenAI via <see cref="OpenAiPlannerClient"/>.</summary>
    OpenAi,
}

/// <summary>CreativeSetPlanner provider selection.</summary>
public sealed class PlannerOptions
{
    /// <summary>
    /// Which LLM plans the scene. REQUIRED — there is deliberately no default, so an environment that forgets to
    /// name one fails at startup instead of booting.
    /// <para>
    /// A default here is worse than a missing value: the planner degrades silently by design (see
    /// <see cref="ThrowOnFailure"/>), so falling back to a vendor whose key that environment never configured
    /// produces no error at all — just every render quietly running on <c>FallbackScenePlanner</c>'s
    /// deterministic plans instead of the LLM's. That is invisible in logs and visible only as duller images,
    /// which is the one failure this product cannot afford to hide.
    /// </para>
    /// </summary>
    [Required]
    public PlannerProvider? Provider { get; init; }

    /// <summary>
    /// When true (the DEFAULT), a planner failure — no API key, an HTTP error from the vendor, or too-few /
    /// invalid plans — fails the render with the real cause instead of degrading to
    /// <see cref="FallbackScenePlanner"/>'s deterministic plans.
    /// <para>
    /// Defaulting to true is a product decision, not a diagnostic one. Degrading is only "safe" if a duller image
    /// counts as success — and here it does not: the jeweler pays credits for it, keeps it, and publishes it. A
    /// failed render refunds and can be retried; a silently-downgraded one cannot be taken back, and nothing in
    /// the logs or the UI tells anyone it happened.
    /// </para>
    /// <para>
    /// The cost is accepted deliberately: a transient vendor outage now fails renders instead of quietly
    /// producing weaker ones. Set false only to trade image quality for availability during a known outage.
    /// </para>
    /// </summary>
    public bool ThrowOnFailure { get; init; } = true;
}

/// <summary>fal.ai queue-API settings. <see cref="ApiKey"/> is a secret — set via <c>dotnet user-secrets</c>
/// in development or an environment variable in production.</summary>
public sealed class FalAiOptions
{
    // ─── Connection ───────────────────────────────────────────────────────────

    /// <summary>fal.ai queue base URL. Requests go to <c>{BaseUrl}/{modelId}</c>.</summary>
    public string BaseUrl { get; init; } = "https://queue.fal.run";

    /// <summary>fal.ai API key, sent as the <c>Authorization: Key {ApiKey}</c> header.</summary>
    public string? ApiKey { get; init; }

    // ─── Edit models (per quality tier) ──────────────────────────────────────

    /// <summary>Edit model for the Social tier (≤1080 px, cost-sensitive) — must support multi-image
    /// input for reference/multi-product composition.</summary>
    public string SocialModelId { get; init; } = "fal-ai/nano-banana-2/edit";

    /// <summary>Edit model for the Premium tier (2K, highest fidelity, multi-image capable).</summary>
    public string PremiumModelId { get; init; } = "fal-ai/nano-banana-2/edit";

    /// <summary>Resolves the edit model id for a tier — the single point both the provider call and the
    /// per-asset audit record read from.</summary>
    public string ModelForTier(Domain.AiStudio.Studio.AiImageTier tier) =>
        tier == Domain.AiStudio.Studio.AiImageTier.Premium ? PremiumModelId : SocialModelId;

    // ─── Background removal ───────────────────────────────────────────────────

    /// <summary>Background-removal model.</summary>
    public string BackgroundRemovalModelId { get; init; } = "fal-ai/birefnet/v2";

    // ─── Print/4K upscale ─────────────────────────────────────────────────────

    /// <summary>Pixel-upscale model for Print/4K masters — never a generative re-render, the approved
    /// image is preserved exactly (playbook §6). Takes a free-form <c>upscale_factor</c>, so it honours
    /// <see cref="ImageQueueOptions.UpscaleTargetLongEdge"/> exactly.</summary>
    public string UpscaleModelId { get; init; } = "fal-ai/seedvr/upscale/image";

    // ─── Content safety ───────────────────────────────────────────────────────

    /// <summary>Nano Banana 2 moderation tolerance, "1" (strictest) – "6" (most permissive); sent as a
    /// string per fal's API. Only sent for models that support it (see <c>FalNanoBananaEditProfile</c>).</summary>
    [Range(1, 6)]
    public string SafetyTolerance { get; init; } = "4";
}
