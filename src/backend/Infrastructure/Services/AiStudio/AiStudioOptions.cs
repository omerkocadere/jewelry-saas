using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Which <see cref="Application.Common.Interfaces.AiStudio.IAiImageProvider"/> implementation to wire.</summary>
public enum AiImageProviderKind
{
    /// <summary>Deterministic offline placeholder (default).</summary>
    Stub,

    /// <summary>Real fal.ai provider (FLUX.2 Pro edit + BiRefNet v2).</summary>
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

    /// <summary>Image-edit model used for variations.</summary>
    public string EditModelId { get; init; } = "fal-ai/flux-2-pro/edit";

    /// <summary>Background-removal model.</summary>
    public string BackgroundRemovalModelId { get; init; } = "fal-ai/birefnet/v2";

    /// <summary>Seconds between queue-status polls.</summary>
    [Range(1, 60)]
    public int PollIntervalSeconds { get; init; } = 2;

    /// <summary>Maximum seconds to wait for a single queued request to complete before giving up.</summary>
    [Range(10, 600)]
    public int PollTimeoutSeconds { get; init; } = 180;

    /// <summary>FLUX safety tolerance, "1" (strictest) – "5" (most permissive). Default "2".</summary>
    [Range(1, 5)]
    public string SafetyTolerance { get; init; } = "2";
}
