using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>Progress snapshot of a render job; the frontend polls this until the status is terminal.</summary>
public sealed record AiStudioJobDto
{
    public AiStudioJobStatus Status { get; init; }
    public string? FailureReason { get; init; }
    public IReadOnlyList<AiStudioAssetDto> Assets { get; init; } = [];
}
