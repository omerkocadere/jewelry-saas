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

    /// <summary>A/B-1 switch (playbook §2): skips the BiRefNet cutout and edits the source image
    /// directly. Default false = today's cutout-first pipeline.</summary>
    public bool SkipBackgroundRemoval { get; init; }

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
