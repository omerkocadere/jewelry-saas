using System.Globalization;
using System.Text;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Composes a preset's structured fields into a single positive prompt plus the render parameters the
/// provider needs. Wording lives here so the stub (S3) and the real fal.ai provider (S5) issue identical
/// instructions. Pure and deterministic — the same preset always yields the same <see cref="RenderSpec"/>.
/// </summary>
public static class PromptComposer
{
    public static RenderSpec Compose(AiStudioPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);

        var sb = new StringBuilder(preset.BasePrompt.TrimEnd('.'))
            .Append(". Scene: ")
            .Append(preset.SceneIntent.TrimEnd('.'))
            .Append(". Lighting: ")
            .Append(preset.Lighting.TrimEnd('.'))
            .Append(". Preserve the exact shape, proportions, metal finish and gemstones of the original ")
            .Append("piece. Photorealistic, ultra-detailed, professional jewelry product photography.");

        if (!string.IsNullOrWhiteSpace(preset.NegativePack))
            sb.Append("\n\nAvoid: ").Append(preset.NegativePack);

        return new RenderSpec(sb.ToString(), StableSeed(preset.Key));
    }

    /// <summary>
    /// Framework-independent, stable hash of the preset key. <see cref="string.GetHashCode()"/> is randomized
    /// per process, so it can't be used for a reproducible seed. FNV-1a over the lowercase key, clamped
    /// non-negative.
    /// </summary>
    private static int StableSeed(string key)
    {
        const uint offsetBasis = 2166136261;
        const uint prime = 16777619;

        var hash = offsetBasis;
        foreach (var ch in key.ToLower(CultureInfo.InvariantCulture))
        {
            hash ^= ch;
            hash *= prime;
        }

        return (int)(hash & int.MaxValue);
    }
}
