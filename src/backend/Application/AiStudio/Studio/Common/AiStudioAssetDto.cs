namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>One generated variation, ready for display: its 1-based number (1..N) and public URL.</summary>
public sealed record AiStudioAssetDto
{
    public int VariationNumber { get; init; }
    public string Url { get; init; } = string.Empty;
}
