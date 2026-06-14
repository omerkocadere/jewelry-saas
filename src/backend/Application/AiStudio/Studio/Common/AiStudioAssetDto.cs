namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>One generated variation, ready for display: its 1-based index and public URL.</summary>
public sealed record AiStudioAssetDto
{
    public int VariationIndex { get; init; }
    public string Url { get; init; } = string.Empty;
}
