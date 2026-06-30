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

    /// <summary>
    /// Enforces that <see cref="FalAiOptions.ApiKey"/> is set whenever <see cref="Provider"/> is
    /// <see cref="AiImageProviderKind.FalAi"/>. Runs as part of <c>ValidateOnStart()</c>
    /// (see <see cref="Configuration.OptionsServiceExtensions"/>), so misconfiguration fails at
    /// app startup rather than on the first render request.
    /// </summary>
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

/// <summary>
/// fal.ai queue-API settings. <see cref="ApiKey"/> is a secret (only required when the provider is FalAi):
/// set via <c>dotnet user-secrets</c> in development or an environment variable in production.
/// </summary>
public sealed class FalAiOptions
{
    /// <summary>fal.ai queue base URL. Requests go to <c>{BaseUrl}/{modelId}</c>.</summary>
    public string BaseUrl { get; init; } = "https://queue.fal.run";

    /// <summary>fal.ai API key, sent as the <c>Authorization: Key {ApiKey}</c> header.</summary>
    public string? ApiKey { get; init; }

    /// <summary>
    /// Edit model for the Social tier (≤1080 px, cost-sensitive). Must be a multi-image-capable model if
    /// reference / multi-product composition are to work on social-tier channels. Final choice is an A/B
    /// decision (see docs/AI-PLUS-MODEL-SECIMI.md); the native-2K + multi-image default keeps every feature working.
    /// </summary>
    public string SocialModelId { get; init; } = "fal-ai/nano-banana-2/edit";

    /// <summary>Edit model for the Premium tier (2K, highest fidelity). Multi-image capable (reference /
    /// multi-product). Default: Nano Banana 2 (native 2K, 14 reference images, no color drift).</summary>
    public string PremiumModelId { get; init; } = "fal-ai/nano-banana-2/edit";

    /// <summary>Resolves the edit model id for a tier — the single resolution point for the provider call and the
    /// per-asset model-id audit record. Config-driven per tier; there is no hidden global default that can silently
    /// override the configured value.</summary>
    public string ModelForTier(Domain.AiStudio.Studio.AiImageTier tier) =>
        tier == Domain.AiStudio.Studio.AiImageTier.Premium ? PremiumModelId : SocialModelId;

    /// <summary>Background-removal model.</summary>
    public string BackgroundRemovalModelId { get; init; } = "fal-ai/birefnet/v2";

    /// <summary>Seconds between queue-status polls.</summary>
    [Range(1, 60)]
    public int PollIntervalSeconds { get; init; } = 2;

    /// <summary>Maximum seconds to wait for a single queued request to complete before giving up.</summary>
    [Range(10, 600)]
    public int PollTimeoutSeconds { get; init; } = 180;

    /// <summary>Content-safety tolerance for Nano Banana 2's moderation pass, "1" (strictest, blocks most) –
    /// "6" (most permissive); aligned to fal's own default of "4". Jewelry product shots are benign, so the real
    /// risk here is a legitimate photo being falsely blocked — a permissive value minimises that without any
    /// downside. Sent verbatim: fal's <c>safety_tolerance</c> is a string enum, not a number. Only the Nano Banana
    /// request profile includes this field; models without it (e.g. MAI-Image-2.5, which moderates server-side and
    /// non-configurably) never receive it — see <see cref="NanoBananaEditModel"/> / <see cref="MaiImageEditModel"/>.</summary>
    [Range(1, 6)]
    public string SafetyTolerance { get; init; } = "4";
}
