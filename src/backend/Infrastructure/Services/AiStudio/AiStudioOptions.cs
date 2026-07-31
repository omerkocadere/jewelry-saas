using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Which <see cref="Application.Common.Interfaces.AiStudio.IAiImageProvider"/> implementation to wire.</summary>
public enum AiImageProviderKind
{
    /// <summary>Deterministic offline placeholder (default).</summary>
    Stub,

    /// <summary>Real fal.ai provider (per-tier edit model — Nano Banana 2 by default — + BiRefNet v2).</summary>
    FalAi,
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

    /// <summary>Fails startup (not the first request) if Provider=FalAi but no ApiKey is set.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Provider == AiImageProviderKind.FalAi && string.IsNullOrWhiteSpace(FalAi.ApiKey))
            yield return new ValidationResult(
                "AiStudio:Provider is FalAi but AiStudio:FalAi:ApiKey is not set. "
                    + "Set it via 'dotnet user-secrets' (development) or an environment variable (production).",
                [$"{nameof(FalAi)}.{nameof(FalAiOptions.ApiKey)}"]
            );
    }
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
    public PlannerProvider Provider { get; init; } = PlannerProvider.Anthropic;

    /// <summary>Diagnostic toggle. When true, a planner failure (no API key, an HTTP error from the provider, or
    /// too-few/invalid plans) THROWS with the real cause instead of silently degrading to
    /// <see cref="FallbackScenePlanner"/>. Default false — production stays fallback-safe. Set true in dev
    /// (<c>AiStudio__Planner__ThrowOnFailure=true</c>) to surface WHY the LLM planner isn't running instead of
    /// quietly getting the deterministic fallback plans.</summary>
    public bool ThrowOnFailure { get; init; }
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

    /// <summary>A/B-1 switch (playbook §2, decision 2026-07-24): skips the BiRefNet cutout and edits the
    /// source image directly. Default TRUE — direct-edit is now the standard pipeline; set to <c>false</c> to
    /// opt back into cutout-first as a fallback.</summary>
    public bool SkipBackgroundRemoval { get; init; } = true;

    // ─── Print/4K upscale ─────────────────────────────────────────────────────

    /// <summary>Pixel-upscale model for Print/4K masters — never a generative re-render, the approved
    /// image is preserved exactly (playbook §6).</summary>
    public string UpscaleModelId { get; init; } = "fal-ai/seedvr/upscale/image";

    /// <summary>Long-edge pixel target for the Print/4K master; the provider derives the model's
    /// upscale factor from the actual source size (clamped ×1–×4). 4096px ≈ 300 DPI at catalog/poster size.</summary>
    [Range(2048, 8192)]
    public int UpscaleTargetLongEdge { get; init; } = 4096;

    // ─── Queue polling ────────────────────────────────────────────────────────

    /// <summary>Seconds between queue-status polls.</summary>
    [Range(1, 60)]
    public int PollIntervalSeconds { get; init; } = 2;

    /// <summary>Maximum seconds to wait for a single queued request to complete before giving up.</summary>
    [Range(10, 600)]
    public int PollTimeoutSeconds { get; init; } = 180;

    // ─── Content safety ───────────────────────────────────────────────────────

    /// <summary>Nano Banana 2 moderation tolerance, "1" (strictest) – "6" (most permissive); sent as a
    /// string per fal's API. Only sent for models that support it (see <see cref="NanoBananaEditModel"/>).</summary>
    [Range(1, 6)]
    public string SafetyTolerance { get; init; } = "4";
}
