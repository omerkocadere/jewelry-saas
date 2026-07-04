using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>One generated variation, ready for display.</summary>
public sealed record AiStudioAssetDto
{
    /// <summary>The handle for library actions such as link-to-product and iterate-edit.</summary>
    public int Id { get; init; }

    public int VariationNumber { get; init; }

    /// <summary>What it was rendered for — self-describing aspect ratio + the cost basis of an edit.</summary>
    public AiStudioChannel Channel { get; init; }

    /// <summary>Drives the result card's "what this frame is for" badge; <c>null</c> on pre-role rows.</summary>
    public CompositionRole? Role { get; init; }

    /// <summary>Signed CDN URL for the asset image.</summary>
    public string Url { get; init; } = string.Empty;
}
